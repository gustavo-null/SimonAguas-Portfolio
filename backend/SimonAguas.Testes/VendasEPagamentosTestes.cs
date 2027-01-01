using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.ContasReceber;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using Xunit;

namespace SimonAguas.Testes;

public sealed class VendasEPagamentosTestes
{
    // Cada teste recebe uma base exclusiva, sem ler a conexão da API.
    private static SimonAguasContexto NovoContexto() =>
        new(new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static Produto ProdutoTeste(int id, decimal preco) => new()
    {
        Id = id, Nome = $"Produto {id}", IdSincronizacao = Guid.NewGuid(),
        PrecoTroca = preco, Ativo = true
    };

    private static CriarItemVendaDto Troca(int id, int quantidade) => new()
    {
        ProdutoId = id, Modalidade = ModalidadeVenda.Troca, Quantidade = quantidade
    };

    [Fact]
    public async Task SomaProdutosComPrecosDiferentes()
    {
        await using var db = NovoContexto();
        db.Produtos.AddRange(ProdutoTeste(1, 6m), ProdutoTeste(2, 15m));
        await db.SaveChangesAsync();
        var r = await new VendaServico(db).PrepararItensAsync([Troca(1, 1), Troca(2, 2)]);
        Assert.Null(r.Erro);
        Assert.Equal(36m, r.ValorTotal);
        Assert.Equal(2, r.Itens.Count);
    }

    [Fact]
    public async Task AceitaPrecoNegociadoParaCompletoSemPrecoFixo()
    {
        await using var db = NovoContexto();
        db.Produtos.Add(ProdutoTeste(2, 15m));
        await db.SaveChangesAsync();
        var item = new CriarItemVendaDto
        {
            ProdutoId = 2, Quantidade = 2, Modalidade = ModalidadeVenda.GarrafaoCompleto,
            PrecoNegociado = 32.50m, PrecoUnitarioEsperado = 32.50m
        };
        var r = await new VendaServico(db).PrepararItensAsync([item]);
        Assert.Null(r.Erro);
        Assert.Equal(65m, r.ValorTotal);
        Assert.Equal(32.50m, Assert.Single(r.Itens).PrecoUnitario);
    }

    [Theory]
    [InlineData("inativo", "Produto não encontrado ou inativo.")]
    [InlineData("zero", "Quantidade inválida.")]
    [InlineData("negativa", "Quantidade inválida.")]
    [InlineData("precoFixo", "Este produto possui preço fixo.")]
    [InlineData("reajuste", "O preço mudou. Confira a venda antes de sincronizar.")]
    [InlineData("semPreco", "Informe um preço válido para Produto 2.")]
    [InlineData("fracaoCentavo", "Informe um preço válido para Produto 2.")]
    public async Task SegundoItemInvalidoDescartaTodoOTotal(string caso, string erro)
    {
        await using var db = NovoContexto();
        var produto = ProdutoTeste(2, 15m);
        produto.Ativo = caso != "inativo";
        db.Produtos.AddRange(ProdutoTeste(1, 6m), produto);
        await db.SaveChangesAsync();
        var item = Troca(2, 1);
        switch (caso)
        {
            case "zero": item.Quantidade = 0; break;
            case "negativa": item.Quantidade = -1; break;
            case "precoFixo": item.PrecoNegociado = 10m; break;
            case "reajuste": item.PrecoUnitarioEsperado = 14m; break;
            case "semPreco":
            case "fracaoCentavo":
                item.Modalidade = ModalidadeVenda.GarrafaoCompleto;
                if (caso == "fracaoCentavo") item.PrecoNegociado = 32.001m;
                break;
        }
        var r = await new VendaServico(db).PrepararItensAsync([Troca(1, 1), item]);
        Assert.Equal(erro, r.Erro);
        Assert.Empty(r.Itens);
        Assert.Equal(0m, r.ValorTotal);
    }

    [Fact]
    public async Task VendaSemItensEhRecusada()
    {
        await using var db = NovoContexto();
        var r = await new VendaServico(db).PrepararItensAsync([]);
        Assert.Equal("Informe pelo menos um produto.", r.Erro);
    }

    // Somente validações anteriores à transação. A quitação usa MySQL no TestePepsMySql.
    [Theory]
    [InlineData("zero", "Valor de pagamento inválido.")]
    [InlineData("negativo", "Valor de pagamento inválido.")]
    [InlineData("fracaoCentavo", "Valor de pagamento inválido.")]
    [InlineData("forma", "Forma de pagamento inválida.")]
    [InlineData("id", "Identificador de sincronização inválido.")]
    public async Task PagamentoInvalidoEhRecusadoAntesDaTransacao(string caso, string erro)
    {
        await using var db = NovoContexto();
        var dto = new RegistrarPagamentoDto
        {
            IdSincronizacao = caso == "id" ? Guid.Empty : Guid.NewGuid(),
            FormaPagamento = caso == "forma" ? (FormaPagamento)99 : FormaPagamento.Pix,
            Valor = caso switch
            {
                "zero" => 0m, "negativo" => -1m, "fracaoCentavo" => 12.001m, _ => 12m
            }
        };
        var r = await new ContaReceberServico(db).RegistrarPagamentoAsync(1, dto);
        Assert.Equal(erro, r.Erro);
        Assert.Null(r.Pagamento);
        Assert.False(r.JaExistia);
        Assert.False(await db.Pagamentos.AnyAsync());
    }

    [Theory]
    [InlineData(TipoPendencia.Fiado, "Fiado")]
    [InlineData(TipoPendencia.PixPendente, "Pix pendente")]
    public void HistoricoDistinguePendenciaDeQuitacaoPosterior(TipoPendencia tipo, string situacao)
    {
        var data = new DateTime(2026, 12, 27, 14, 0, 0, DateTimeKind.Utc);
        var venda = new Venda
        {
            Cliente = new Cliente { Nome = "Cliente de teste" },
            DataVenda = data, ValorTotal = 12m,
            ContaReceber = new ContaReceber { TipoPendencia = tipo }
        };
        var aberta = VendaServico.ConverterParaDto(venda);
        Assert.Equal(situacao, aberta.Situacao);
        Assert.Equal(12m, aberta.SaldoPendente);
        Assert.Null(aberta.DataPagamento);

        venda.Pagamentos.Add(new Pagamento
        {
            Valor = 12m, FormaPagamento = FormaPagamento.Pix, DataPagamento = data.AddDays(1)
        });
        var paga = VendaServico.ConverterParaDto(venda);
        Assert.Equal("Pago", paga.Situacao);
        Assert.Equal(12m, paga.ValorRecebido);
        Assert.Equal(0m, paga.SaldoPendente);
        Assert.Null(paga.TipoPendencia);
        Assert.Equal("Pix", paga.FormaPagamento);
        Assert.Equal(data, paga.DataVenda);
        Assert.Equal(data.AddDays(1), paga.DataPagamento);
    }
}
