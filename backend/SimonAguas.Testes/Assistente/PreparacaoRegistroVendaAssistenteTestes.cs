using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class PreparacaoRegistroVendaAssistenteTestes
{
    [Theory]
    [InlineData(PagamentoRascunho.DinheiroRecebido, FormaPagamento.Dinheiro, null)]
    [InlineData(PagamentoRascunho.PixRecebido, FormaPagamento.Pix, null)]
    [InlineData(PagamentoRascunho.Fiado, null, TipoPendencia.Fiado)]
    [InlineData(PagamentoRascunho.PixPendente, null, TipoPendencia.PixPendente)]
    public async Task MapeiaSomentePagamentoConfirmado(PagamentoRascunho pagamento,
        FormaPagamento? forma, TipoPendencia? pendencia)
    {
        await using var banco = Banco();
        var r = Completo();
        r.Pagamento = pagamento;
        if (forma.HasValue) r.ValorRecebidoConfirmado = 12m;
        if (pendencia.HasValue) r.Vencimento = new DateOnly(2027, 1, 5);
        var id = Guid.NewGuid();
        var resultado = await Servico(banco).PrepararAsync(r, id);
        Assert.Null(resultado.Erro);
        var dto = Assert.IsType<CriarVendaDto>(resultado.Dto);
        Assert.Equal(id, dto.IdSincronizacao);
        Assert.Equal(1, dto.ClienteId);
        Assert.True(dto.Entrega);
        Assert.Equal(2, dto.VaziosDevolvidos);
        Assert.Equal(forma, dto.FormaPagamento);
        Assert.Equal(pendencia, dto.TipoPendencia);
        Assert.Equal(r.Vencimento, dto.DataVencimento);
        Assert.Equal(6m, Assert.Single(dto.Itens).PrecoUnitarioEsperado);
        Assert.Equal(2, Assert.Single(dto.Itens).Quantidade);
        Assert.Empty(await banco.Vendas.ToListAsync());
        Assert.Empty(await banco.Pagamentos.ToListAsync());
        Assert.Empty(await banco.MovimentacoesEstoque.ToListAsync());
    }

    [Theory]
    [InlineData("preco")]
    [InlineData("endereco")]
    [InlineData("vazios")]
    [InlineData("pagamento")]
    [InlineData("quantidade")]
    [InlineData("transferencia")]
    public async Task PendenciasBloqueiamPreparacao(string campo)
    {
        await using var banco = Banco();
        var r = Completo();
        switch (campo)
        {
            case "preco": r.Itens[0] = r.Itens[0] with { PrecoConfirmado = null }; break;
            case "endereco": r.Endereco = "Outro endereço"; break;
            case "vazios": r.VaziosDevolvidos = null; break;
            case "pagamento": r.Pagamento = PagamentoRascunho.PixRecebido; break;
            case "quantidade": r.Itens[0] = r.Itens[0] with { Quantidade = 0 }; break;
            case "transferencia": r.Itens[0] = r.Itens[0] with { Modalidade = ModalidadeVenda.Transferencia }; break;
        }
        var resultado = await Servico(banco).PrepararAsync(r, Guid.NewGuid());
        Assert.Null(resultado.Dto);
        Assert.False(string.IsNullOrWhiteSpace(resultado.Erro));
        Assert.Empty(await banco.Vendas.ToListAsync());
    }

    [Fact]
    public async Task ChaveVaziaNaoPreparaVenda()
    {
        await using var banco = Banco();
        Assert.Null((await Servico(banco).PrepararAsync(Completo(), Guid.Empty)).Dto);
    }

    [Fact]
    public async Task PrecoAlteradoExigeNovaConfirmacao()
    {
        await using var banco = Banco();
        (await banco.Produtos.FindAsync(1))!.PrecoTroca = 7m;
        await banco.SaveChangesAsync();
        banco.ChangeTracker.Clear();
        Assert.Null((await Servico(banco).PrepararAsync(Completo(), Guid.NewGuid())).Dto);
    }

    [Fact]
    public async Task DtoNaoCompartilhaListasComRascunho()
    {
        await using var banco = Banco();
        var r = Completo();
        var resultado = await Servico(banco).PrepararAsync(r, Guid.NewGuid());
        var dto = Assert.IsType<CriarVendaDto>(resultado.Dto);
        r.Itens.Clear();
        Assert.Single(dto.Itens);
    }

    private static PreparacaoRegistroVendaAssistenteServico Servico(SimonAguasContexto banco) =>
        new(new MontagemRascunhoVendaServico(banco, new VendaServico(banco)));

    private static RascunhoVendaAssistenteDto Completo()
    {
        var r = new RascunhoVendaAssistenteDto
        {
            IntencaoValida = true,
            Cliente = new ClienteConfirmadoDto(1, "João Teste", "Rua Teste", null),
            Entrega = true, RecebimentoConfirmado = true, Endereco = "Rua Teste",
            VaziosDevolvidos = 2, Pagamento = PagamentoRascunho.PixPendente
        };
        r.Itens.Add(new(1, 2, ModalidadeVenda.Troca, PrecoConfirmado: 6m));
        return r;
    }

    private static SimonAguasContexto Banco()
    {
        var opcoes = new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var banco = new SimonAguasContexto(opcoes);
        banco.Database.EnsureCreated();
        banco.Clientes.Add(new Cliente { Id = 1, Nome = "João Teste",
            Endereco = "Rua Teste", IdSincronizacao = Guid.NewGuid() });
        banco.Produtos.Add(new Produto { Id = 1, Nome = "Demoágua", PrecoTroca = 6m,
            PrecoCompleto = 26m, AdicionalTransferencia = 1m, IdSincronizacao = Guid.NewGuid() });
        banco.SaveChanges();
        banco.ChangeTracker.Clear();
        return banco;
    }
}
