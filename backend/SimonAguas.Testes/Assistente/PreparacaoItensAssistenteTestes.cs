using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class PreparacaoItensAssistenteTestes
{
    [Fact]
    public async Task PedidoExplicito_UsaPrecoAtualDoServicoOficial()
    {
        await using var banco = CriarBanco();
        var resultado = await Preparar(banco, Pedido("DEMOÁGUA", 2, "troca"));
        Assert.Equal(12m, resultado.ValorTotalEstimado);
        var item = Assert.Single(resultado.Itens);
        Assert.Equal(1, item.ProdutoId);
        Assert.Equal(6m, item.PrecoUnitario);
        Assert.True(resultado.RequerConfirmacao);
        Assert.False(banco.ChangeTracker.HasChanges());
        Assert.Empty(await banco.Vendas.ToListAsync());
    }

    [Fact]
    public async Task VariosProdutos_CalculaTotalPeloServicoOficial()
    {
        await using var banco = CriarBanco();
        var pedido = Pedido("Demoágua", 2, "troca");
        pedido.Itens.Add(new ItemPedidoDto
            { Produto = "Testeágua", Quantidade = 3, TipoVenda = "troca" });
        var resultado = await Preparar(banco, pedido);
        Assert.Equal(33m, resultado.ValorTotalEstimado);
        Assert.Equal(2, resultado.Itens.Count);
    }

    [Fact]
    public async Task PedidoGenericoComHabito_SugereMarcaETipoMantendoQuantidadeAtual()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 3, quantidade: 5);
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 7, quantidade: 1);
        var resultado = await Preparar(banco, Pedido("águas", 2, null), Confirmado());

        Assert.Equal(2, resultado.VendasHistoricoAnalisadas);
        var item = Assert.Single(resultado.Itens);
        Assert.Equal("historico", item.OrigemProduto);
        Assert.Equal("historico", item.OrigemModalidade);
        Assert.Equal("Troca", item.Modalidade);
        Assert.Equal(2, item.Quantidade);
        Assert.Equal(6m, item.PrecoUnitario); // preço antigo era 4
        Assert.Equal(12m, resultado.ValorTotalEstimado);
        Assert.True(resultado.RequerConfirmacao);
        Assert.NotEmpty(resultado.Pendencias);
    }

    [Fact]
    public async Task NaoConsultaHistoricoSemClienteConfirmado()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 3);
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 7);
        var pedido = Pedido("água", 2, null);
        pedido.Cliente = "João Teste";
        var resultado = await Preparar(banco, pedido);

        Assert.Equal(0, resultado.VendasHistoricoAnalisadas);
        Assert.Null(Assert.Single(resultado.Itens).ProdutoId);
        Assert.Null(resultado.ValorTotalEstimado);
    }

    [Fact]
    public async Task MarcaExplicitaTemPrioridadeSobreHistorico()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 3);
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 7);
        var resultado = await Preparar(banco, Pedido("Testeágua", 2, "troca"), Confirmado());
        Assert.Equal(2, Assert.Single(resultado.Itens).ProdutoId);
        Assert.Equal(14m, resultado.ValorTotalEstimado);
    }

    [Fact]
    public async Task MarcaDesconhecida_NaoSubstituiPeloProdutoHabitual()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 3);
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 7);
        var resultado = await Preparar(banco, Pedido("Marca Inexistente", 2, "troca"), Confirmado());
        Assert.Null(Assert.Single(resultado.Itens).ProdutoId);
        Assert.Null(resultado.ValorTotalEstimado);
    }

    [Fact]
    public async Task HistoricoMisturado_NaoPresumeProduto()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 1);
        Registrar(banco, 1, 2, ModalidadeVenda.Troca, dias: 2);
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 3);
        var resultado = await Preparar(banco, Pedido("água", 2, null), Confirmado());
        Assert.Equal(3, resultado.VendasHistoricoAnalisadas);
        Assert.Null(Assert.Single(resultado.Itens).ProdutoId);
    }

    [Fact]
    public async Task PepsDividido_NaoContaUmaVendaComoVarias()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 1, linhas: 3);
        var resultado = await Preparar(banco, Pedido(null, 2, null), Confirmado());
        Assert.Equal(1, resultado.VendasHistoricoAnalisadas);
        Assert.Null(Assert.Single(resultado.Itens).ProdutoId);
    }

    [Fact]
    public async Task HistoricoAntigoOuDeOutroClienteOuEntregaPendente_NaoInfluencia()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 181);
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 2, pendente: true);
        Registrar(banco, 2, 1, ModalidadeVenda.Troca, dias: 3);
        Registrar(banco, 2, 1, ModalidadeVenda.Troca, dias: 4);
        var resultado = await Preparar(banco, Pedido("água", 2, null), Confirmado());
        Assert.Equal(0, resultado.VendasHistoricoAnalisadas);
        Assert.Null(Assert.Single(resultado.Itens).ProdutoId);
    }

    [Fact]
    public async Task TipoExplicito_NaoSubstituiPeloTipoHabitual()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 1);
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 2);
        var resultado = await Preparar(banco, Pedido("Demoágua", 1, "garrafão completo"), Confirmado());
        Assert.Equal("GarrafaoCompleto", Assert.Single(resultado.Itens).Modalidade);
        Assert.Equal(26m, resultado.ValorTotalEstimado);
    }

    [Fact]
    public async Task TransferenciaHabitual_NaoPresumeModalidadeEspecial()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Transferencia, dias: 1);
        Registrar(banco, 1, 1, ModalidadeVenda.Transferencia, dias: 2);
        var resultado = await Preparar(banco, Pedido("água", 2, null), Confirmado());
        Assert.Equal(1, Assert.Single(resultado.Itens).ProdutoId);
        Assert.Null(resultado.Itens[0].Modalidade);
        Assert.Null(resultado.ValorTotalEstimado);
    }

    [Fact]
    public async Task TransferenciaExplicita_UsaAdicionalDoCadastro()
    {
        await using var banco = CriarBanco();
        var resultado = await Preparar(banco, Pedido("Demoágua", 2, "transferência"));
        Assert.Equal(15m, resultado.ValorTotalEstimado);
        Assert.Contains(resultado.Pendencias, p => p.Contains("transferência"));
    }

    [Fact]
    public async Task GarrafaoComPrecoNegociado_NaoUsaValorSugeridoPelaIa()
    {
        await using var banco = CriarBanco();
        var pedido = Pedido("Testeágua", 1, "garrafão completo");
        pedido.Itens[0].PrecoReferenciado = 30m;
        var resultado = await Preparar(banco, pedido);
        Assert.Null(resultado.ValorTotalEstimado);
        Assert.Contains(resultado.Pendencias, p => p.Contains("preço negociado"));
    }

    [Fact]
    public async Task PrecoCitadoDivergente_ApresentaPrecoAtualSemTotalConfirmado()
    {
        await using var banco = CriarBanco();
        var pedido = Pedido("Demoágua", 2, "troca");
        pedido.Itens[0].PrecoReferenciado = 5m;
        var resultado = await Preparar(banco, pedido);
        Assert.Equal(6m, Assert.Single(resultado.Itens).PrecoUnitario);
        Assert.Null(resultado.ValorTotalEstimado);
        Assert.Contains(resultado.Pendencias, p => p.Contains("preço citado"));
    }

    [Fact]
    public async Task QuantidadeAusente_NaoRepeteQuantidadeAntiga()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 1, quantidade: 4);
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 2, quantidade: 4);
        var resultado = await Preparar(banco, Pedido("água", null, null), Confirmado());
        Assert.Null(Assert.Single(resultado.Itens).Quantidade);
        Assert.Null(resultado.ValorTotalEstimado);
    }

    [Fact]
    public async Task PedidoAmbiguo_NaoPreparaItens()
    {
        await using var banco = CriarBanco();
        var pedido = Pedido("Demoágua", 2, "troca");
        pedido.PossuiAmbiguidade = true;
        var resultado = await Preparar(banco, pedido);
        Assert.Empty(resultado.Itens);
        Assert.Null(resultado.ValorTotalEstimado);
    }

    [Fact]
    public async Task ProdutoInativo_NaoPodeSerSugerido()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 1);
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 2);
        var produto = await banco.Produtos.SingleAsync(p => p.Id == 1);
        produto.Ativo = false;
        await banco.SaveChangesAsync();
        var resultado = await Preparar(banco, Pedido("água", 2, null), Confirmado());
        Assert.Null(Assert.Single(resultado.Itens).ProdutoId);
        Assert.Null(resultado.ValorTotalEstimado);
    }

    [Fact]
    public async Task SomaParcial_NaoApareceComoTotalDoPedido()
    {
        await using var banco = CriarBanco();
        var pedido = Pedido("Demoágua", 2, "troca");
        pedido.Itens.Add(new() { Produto = "Testeágua", Quantidade = 1, TipoVenda = null });
        var resultado = await Preparar(banco, pedido);
        Assert.Equal(12m, resultado.Itens[0].Subtotal);
        Assert.Null(resultado.Itens[1].Subtotal);
        Assert.Null(resultado.ValorTotalEstimado);
    }

    [Fact]
    public async Task HistoricoComMarcasMisturadas_OrdenaOpcoesPorComprasDistintas()
    {
        await using var banco = CriarBanco();
        for (var dia = 1; dia <= 6; dia++)
            Registrar(banco, 1, 2, ModalidadeVenda.Troca, dias: dia);
        for (var dia = 7; dia <= 9; dia++)
            Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: dia);
        var mista = new Venda
        {
            IdSincronizacao = Guid.NewGuid(), ClienteId = 1,
            DataVenda = DateTime.UtcNow.AddDays(-10),
            ValorTotal = 8m,
            Itens = new()
            {
                new() { IdSincronizacao = Guid.NewGuid(), ProdutoId = 1,
                    Modalidade = ModalidadeVenda.Troca, Quantidade = 1, PrecoUnitario = 4m },
                new() { IdSincronizacao = Guid.NewGuid(), ProdutoId = 2,
                    Modalidade = ModalidadeVenda.Troca, Quantidade = 1, PrecoUnitario = 4m }
            }
        };
        banco.Vendas.Add(mista);
        await banco.SaveChangesAsync();
        banco.ChangeTracker.Clear();

        var resultado = await Preparar(banco, Pedido("água", 2, null), Confirmado());
        var item = Assert.Single(resultado.Itens);
        Assert.Null(item.ProdutoId);
        Assert.Equal(10, resultado.VendasHistoricoAnalisadas);
        Assert.Equal(new[] { 2, 1 }, item.OpcoesProduto.Select(o => o.ProdutoId).ToArray());
        Assert.Equal(new[] { 7, 4 }, item.OpcoesProduto.Select(o => o.ComprasComProduto).ToArray());
        Assert.All(item.OpcoesProduto, o => Assert.Equal("Troca", o.ModalidadeHabitual));
    }

    [Fact]
    public async Task EscolhaExplicita_ResolveMarcaEUsaModalidadeHabitual()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 1);
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 2);
        Registrar(banco, 1, 2, ModalidadeVenda.Troca, dias: 3);
        Registrar(banco, 1, 2, ModalidadeVenda.Troca, dias: 4);
        var pedido = Pedido("água", 2, null);
        var servico = new PreparacaoItensAssistenteServico(banco, new VendaServico(banco));

        var inicial = await servico.PrepararAsync(pedido, Confirmado());
        Assert.Null(inicial.Itens[0].ProdutoId);

        var resultado = await servico.PrepararAsync(pedido, Confirmado(),
            produtosEscolhidos: new Dictionary<int, int> { [1] = 2 });
        var item = Assert.Single(resultado.Itens);
        Assert.Equal(2, item.ProdutoId);
        Assert.Equal("funcionario", item.OrigemProduto);
        Assert.Equal("historico", item.OrigemModalidade);
        Assert.Equal(14m, resultado.ValorTotalEstimado);
        Assert.Equal("água", pedido.Itens[0].Produto);
        Assert.True(resultado.RequerConfirmacao);
        Assert.False(banco.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task EscolhaInvalida_NaoCaiSilenciosamenteNoHistorico()
    {
        await using var banco = CriarBanco();
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 1);
        Registrar(banco, 1, 1, ModalidadeVenda.Troca, dias: 2);
        var resultado = await new PreparacaoItensAssistenteServico(banco, new VendaServico(banco))
            .PrepararAsync(Pedido("água", 2, null), Confirmado(),
                produtosEscolhidos: new Dictionary<int, int> { [1] = 999 });

        Assert.Null(Assert.Single(resultado.Itens).ProdutoId);
        Assert.Null(resultado.ValorTotalEstimado);
        Assert.Contains(resultado.Pendencias, p => p.Contains("inválida ou indisponível"));
    }

    [Fact]
    public async Task Selecao_NaoSubstituiProdutoExplicitoJaIdentificado()
    {
        await using var banco = CriarBanco();
        var resultado = await new PreparacaoItensAssistenteServico(banco, new VendaServico(banco))
            .PrepararAsync(Pedido("Demoágua", 2, "troca"), null,
                produtosEscolhidos: new Dictionary<int, int> { [1] = 2 });
        Assert.Equal(1, Assert.Single(resultado.Itens).ProdutoId);
        Assert.Equal(12m, resultado.ValorTotalEstimado);
    }

    [Fact]
    public async Task ProdutoDesativado_NaoApareceEntreOpcoesNemPodeSerEscolhido()
    {
        await using var banco = CriarBanco();
        var produto = await banco.Produtos.SingleAsync(p => p.Id == 2);
        produto.Ativo = false;
        await banco.SaveChangesAsync();
        var resultado = await new PreparacaoItensAssistenteServico(banco, new VendaServico(banco))
            .PrepararAsync(Pedido("água", 2, "troca"), null,
                produtosEscolhidos: new Dictionary<int, int> { [1] = 2 });

        var item = Assert.Single(resultado.Itens);
        Assert.Null(item.ProdutoId);
        Assert.Equal(1, Assert.Single(item.OpcoesProduto).ProdutoId);
    }

    [Fact]
    public async Task SemHistorico_ApresentaCatalogoSemInventarPreferencia()
    {
        await using var banco = CriarBanco();
        var resultado = await Preparar(banco, Pedido("água", 2, null));
        var item = Assert.Single(resultado.Itens);
        Assert.Null(item.ProdutoId);
        Assert.Equal(2, item.OpcoesProduto.Count);
        Assert.All(item.OpcoesProduto, o =>
        {
            Assert.Equal(0, o.ComprasComProduto);
            Assert.Null(o.ModalidadeHabitual);
        });
    }

    [Fact]
    public async Task EscolherMarcaSemModalidadeHabitual_MantemPrecoPendente()
    {
        await using var banco = CriarBanco();
        var resultado = await new PreparacaoItensAssistenteServico(banco, new VendaServico(banco))
            .PrepararAsync(Pedido("água", 2, null), null,
                produtosEscolhidos: new Dictionary<int, int> { [1] = 1 });
        var item = Assert.Single(resultado.Itens);
        Assert.Equal(1, item.ProdutoId);
        Assert.Null(item.Modalidade);
        Assert.Null(resultado.ValorTotalEstimado);
    }

    private static Task<PreviaItensAssistenteDto> Preparar(
        SimonAguasContexto banco, InterpretacaoPedidoDto pedido,
        ClienteConfirmadoDto? cliente = null) =>
        new PreparacaoItensAssistenteServico(banco, new VendaServico(banco))
            .PrepararAsync(pedido, cliente);

    private static ClienteConfirmadoDto Confirmado() => new(1, "João Teste", null, null);

    private static InterpretacaoPedidoDto Pedido(string? produto, int? quantidade, string? modalidade) =>
        new()
        {
            Intencao = "registrar_venda",
            Itens = new() { new() { Produto = produto, Quantidade = quantidade, TipoVenda = modalidade } }
        };

    private static SimonAguasContexto CriarBanco()
    {
        var opcoes = new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var banco = new SimonAguasContexto(opcoes);
        banco.Database.EnsureCreated();
        banco.Clientes.AddRange(
            new Cliente { Id = 1, IdSincronizacao = Guid.NewGuid(), Nome = "João Teste" },
            new Cliente { Id = 2, IdSincronizacao = Guid.NewGuid(), Nome = "Maria Teste" });
        banco.Produtos.AddRange(
            new Produto { Id = 1, IdSincronizacao = Guid.NewGuid(), Nome = "Demoágua",
                PrecoTroca = 6m, PrecoCompleto = 26m, AdicionalTransferencia = 1.5m },
            new Produto { Id = 2, IdSincronizacao = Guid.NewGuid(), Nome = "Testeágua",
                PrecoTroca = 7m, PrecoCompleto = null });
        banco.SaveChanges();
        banco.ChangeTracker.Clear();
        return banco;
    }

    private static void Registrar(SimonAguasContexto banco, int clienteId,
        int produtoId, ModalidadeVenda modalidade, int dias,
        int quantidade = 1, int linhas = 1, bool pendente = false)
    {
        var venda = new Venda
        {
            IdSincronizacao = Guid.NewGuid(), ClienteId = clienteId,
            DataVenda = DateTime.UtcNow.AddDays(-dias),
            Entrega = pendente, EntregaAcompanhada = pendente,
            ValorTotal = 4m * quantidade * linhas
        };
        for (var i = 0; i < linhas; i++)
            venda.Itens.Add(new ItemVenda
            {
                IdSincronizacao = Guid.NewGuid(), ProdutoId = produtoId,
                Modalidade = modalidade, Quantidade = quantidade, PrecoUnitario = 4m
            });
        banco.Vendas.Add(venda);
        banco.SaveChanges();
        banco.ChangeTracker.Clear();
    }
}


