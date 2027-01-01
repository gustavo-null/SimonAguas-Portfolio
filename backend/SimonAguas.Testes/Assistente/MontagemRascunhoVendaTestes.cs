using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class MontagemRascunhoVendaTestes
{
    [Theory]
    [InlineData("pix", "declarado_realizado")]
    [InlineData("pix", "prometido")]
    [InlineData("dinheiro", "declarado_realizado")]
    [InlineData("fiado", "prometido")]
    public void InterpretacaoNuncaConfirmaPagamentoOuVazios(string forma, string situacao)
    {
        var pedido = new InterpretacaoPedidoDto
        {
            Intencao = "registrar_venda", ModalidadeRecebimento = "entrega",
            Endereco = "Rua Teste", FormaPagamento = forma, SituacaoPagamento = situacao
        };
        var previa = new PreviaItensAssistenteDto(
            new ItemPreviaAssistenteDto[] { new(1, "Demoágua", 1, "Demoágua", 2,
                "Troca", "historico", "historico", 6m, 12m) }, 12m, 2, Array.Empty<string>());
        var r = MontagemRascunhoVendaServico.Criar(pedido, Confirmado(), previa);
        Assert.Null(r.Pagamento);
        Assert.Null(r.VaziosDevolvidos);
        Assert.Null(r.Endereco);
        Assert.False(r.RecebimentoConfirmado);
        Assert.True(r.Entrega == true);
        Assert.Null(Assert.Single(r.Itens).PrecoConfirmado);
    }

    [Fact]
    public async Task RevisaoCompletaNaoAutorizaVendaNemAlteraBanco()
    {
        await using var banco = Banco();
        var retorno = await Servico(banco).RevisarAsync(Completo());
        Assert.True(retorno.RevisaoCompleta);
        Assert.False(retorno.PodeRegistrar);
        Assert.Equal(12m, retorno.Total);
        Assert.Empty(retorno.EmprestimosEstimados);
        Assert.False(banco.ChangeTracker.HasChanges());
        Assert.Empty(await banco.Vendas.ToListAsync());
        Assert.Empty(await banco.Pagamentos.ToListAsync());
        Assert.Empty(await banco.EmprestimosGarrafao.ToListAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Outro endereço")]
    public async Task EntregaSemEnderecoCadastradoConfirmadoFicaPendente(string? endereco)
    {
        await using var banco = Banco();
        var r = Completo();
        r.Entrega = true;
        r.Endereco = endereco;
        var resultado = await Servico(banco).RevisarAsync(r);
        Assert.False(resultado.RevisaoCompleta);
        Assert.Contains(resultado.Pendencias, p => p.Contains("ndereço"));
    }

    [Fact]
    public async Task EntregaNoEnderecoCadastradoPodeCompletarRevisao()
    {
        await using var banco = Banco();
        var r = Completo();
        r.Entrega = true;
        r.Endereco = "Rua Teste";
        Assert.True((await Servico(banco).RevisarAsync(r)).RevisaoCompleta);
    }

    [Fact]
    public async Task PrecoMudouExigeNovaConfirmacao()
    {
        await using var banco = Banco();
        var r = Completo();
        var produto = await banco.Produtos.FindAsync(1);
        produto!.PrecoTroca = 8m;
        await banco.SaveChangesAsync();
        banco.ChangeTracker.Clear();
        var resultado = await Servico(banco).RevisarAsync(r);
        Assert.Equal(16m, resultado.Total);
        Assert.False(resultado.RevisaoCompleta);
        Assert.Contains(resultado.Pendencias, p => p.Contains("preço atual"));
    }

    [Fact]
    public async Task PagamentoRecebidoTemDeConferirComTotal()
    {
        await using var banco = Banco();
        var r = Completo();
        r.Pagamento = PagamentoRascunho.PixRecebido;
        r.ValorRecebidoConfirmado = 6m;
        Assert.False((await Servico(banco).RevisarAsync(r)).RevisaoCompleta);
        r.ValorRecebidoConfirmado = 12m;
        Assert.True((await Servico(banco).RevisarAsync(r)).RevisaoCompleta);
    }

    [Fact]
    public async Task FiadoExigeVencimento()
    {
        await using var banco = Banco();
        var r = Completo();
        r.Pagamento = PagamentoRascunho.Fiado;
        Assert.False((await Servico(banco).RevisarAsync(r)).RevisaoCompleta);
        r.Vencimento = new DateOnly(2027, 1, 5);
        Assert.True((await Servico(banco).RevisarAsync(r)).RevisaoCompleta);
    }

    [Fact]
    public async Task FiadoEmAbertoImpedeRevisaoCompleta()
    {
        await using var banco = Banco();
        banco.Vendas.Add(new Venda
        {
            IdSincronizacao = Guid.NewGuid(), ClienteId = 1, ValorTotal = 12m,
            ContaReceber = new ContaReceber
            {
                IdSincronizacao = Guid.NewGuid(), TipoPendencia = TipoPendencia.Fiado
            }
        });
        await banco.SaveChangesAsync();
        banco.ChangeTracker.Clear();
        var r = Completo();
        r.Pagamento = PagamentoRascunho.Fiado;
        r.Vencimento = new DateOnly(2027, 1, 5);
        var revisao = await Servico(banco).RevisarAsync(r);
        Assert.False(revisao.RevisaoCompleta);
        Assert.Contains(revisao.Pendencias, p => p.Contains("fiado em aberto"));
    }

    [Fact]
    public async Task VaziosNaoPodemSerPresumidos()
    {
        await using var banco = Banco();
        var r = Completo();
        r.VaziosDevolvidos = null;
        Assert.False((await Servico(banco).RevisarAsync(r)).RevisaoCompleta);
        r.VaziosDevolvidos = 0;
        var resultado = await Servico(banco).RevisarAsync(r);
        Assert.True(resultado.RevisaoCompleta);
        Assert.Equal(2, resultado.EmprestimosEstimados[1]);
    }

    [Fact]
    public async Task TrocaMistaParcialExigeDetalhamento()
    {
        await using var banco = Banco();
        var r = Completo();
        r.Itens.Add(new(2, 2, ModalidadeVenda.Troca, PrecoConfirmado: 7m));
        Assert.False((await Servico(banco).RevisarAsync(r)).RevisaoCompleta);
        r.VaziosPorProduto = new() { new() { ProdutoId = 1, Quantidade = 2 } };
        var resultado = await Servico(banco).RevisarAsync(r);
        Assert.True(resultado.RevisaoCompleta);
        Assert.Equal(2, resultado.EmprestimosEstimados[2]);
    }

    [Fact]
    public async Task CompletoNegociadoPrecisaDePrecoManual()
    {
        await using var banco = Banco();
        var r = Completo();
        r.Itens[0] = new(2, 1, ModalidadeVenda.GarrafaoCompleto);
        r.VaziosDevolvidos = 0;
        Assert.Null((await Servico(banco).RevisarAsync(r)).Total);
        r.Itens[0] = new(2, 1, ModalidadeVenda.GarrafaoCompleto, 25m, 25m);
        var resultado = await Servico(banco).RevisarAsync(r);
        Assert.Equal(25m, resultado.Total);
        Assert.True(resultado.RevisaoCompleta);
    }

    [Fact]
    public async Task ProdutoInativoImpedeTotal()
    {
        await using var banco = Banco();
        var r = Completo();
        var produto = await banco.Produtos.FindAsync(1);
        produto!.Ativo = false;
        await banco.SaveChangesAsync();
        banco.ChangeTracker.Clear();
        var resultado = await Servico(banco).RevisarAsync(r);
        Assert.Null(resultado.Total);
        Assert.False(resultado.RevisaoCompleta);
    }

    [Fact]
    public async Task ClienteInativoImpedeRevisaoCompleta()
    {
        await using var banco = Banco();
        var cliente = await banco.Clientes.FindAsync(1);
        cliente!.Ativo = false;
        await banco.SaveChangesAsync();
        banco.ChangeTracker.Clear();
        Assert.False((await Servico(banco).RevisarAsync(Completo())).RevisaoCompleta);
    }

    [Fact]
    public async Task TransferenciaExigeEtapaEspecifica()
    {
        await using var banco = Banco();
        var r = Completo();
        r.Itens[0] = new(1, 2, ModalidadeVenda.Transferencia, PrecoConfirmado: 7m);
        r.VaziosDevolvidos = 0;
        var resultado = await Servico(banco).RevisarAsync(r);
        Assert.Equal(14m, resultado.Total);
        Assert.False(resultado.RevisaoCompleta);
        Assert.Contains(resultado.Pendencias, p => p.Contains("transferência"));
    }

    [Fact]
    public async Task IntencaoAmbiguaNaoCompletaRevisao()
    {
        await using var banco = Banco();
        var pedido = new InterpretacaoPedidoDto { Intencao = "registrar_venda", PossuiAmbiguidade = true };
        var r = MontagemRascunhoVendaServico.Criar(pedido, Confirmado(),
            new(Array.Empty<ItemPreviaAssistenteDto>(), null, 0, Array.Empty<string>()));
        Assert.False((await Servico(banco).RevisarAsync(r)).RevisaoCompleta);
    }

    private static ClienteConfirmadoDto Confirmado() => new(1, "João Teste", "Rua Teste", null);
    private static RascunhoVendaAssistenteDto Completo()
    {
        var r = new RascunhoVendaAssistenteDto
        {
            IntencaoValida = true, Cliente = Confirmado(), Entrega = false,
            RecebimentoConfirmado = true, VaziosDevolvidos = 2,
            Pagamento = PagamentoRascunho.PixPendente
        };
        r.Itens.Add(new(1, 2, ModalidadeVenda.Troca, PrecoConfirmado: 6m));
        return r;
    }
    private static MontagemRascunhoVendaServico Servico(SimonAguasContexto banco) =>
        new(banco, new VendaServico(banco));

    private static SimonAguasContexto Banco()
    {
        var opcoes = new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var banco = new SimonAguasContexto(opcoes);
        banco.Database.EnsureCreated();
        banco.Clientes.Add(new Cliente { Id = 1, Nome = "João Teste",
            Endereco = "Rua Teste", IdSincronizacao = Guid.NewGuid() });
        banco.Produtos.AddRange(
            new Produto { Id = 1, Nome = "Demoágua", PrecoTroca = 6m, PrecoCompleto = 26m,
                AdicionalTransferencia = 1m, IdSincronizacao = Guid.NewGuid() },
            new Produto { Id = 2, Nome = "Testeágua", PrecoTroca = 7m,
                IdSincronizacao = Guid.NewGuid() });
        banco.SaveChanges();
        banco.ChangeTracker.Clear();
        return banco;
    }
}
