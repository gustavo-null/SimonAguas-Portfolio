using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using Xunit;

namespace SimonAguas.Testes;

public class TransferenciaTestes
{
    private static async Task<SimonAguasContexto> CriarAsync(decimal preco, decimal adicional = 1m)
    {
        var db = new SimonAguasContexto(new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Produtos.Add(new Produto { Id = 1, Nome = "Teste", IdSincronizacao = Guid.NewGuid(),
            PrecoTroca = preco, AdicionalTransferencia = adicional, Ativo = true });
        await db.SaveChangesAsync();
        return db;
    }

    private static CriarItemVendaDto Item(int q) => new()
    {
        ProdutoId = 1, Quantidade = q, Modalidade = ModalidadeVenda.Transferencia
    };

    [Theory]
    [InlineData(6, 3, 21)]
    [InlineData(15, 2, 32)]
    [InlineData(17, 1, 18)]
    public async Task AdicionalPorUnidade(int preco, int quantidade, int total)
    {
        await using var db = await CriarAsync(preco);
        var r = await new VendaServico(db).PrepararItensAsync([Item(quantidade)]);
        Assert.Null(r.Erro);
        Assert.Equal((decimal)total, r.ValorTotal);
        var item = Assert.Single(r.Itens);
        Assert.Equal(1m, item.AdicionalUnitario);
        Assert.Null(item.AvisoRegistrado);
        Assert.Null(item.RecusouCompra);
    }

    [Fact]
    public async Task PermiteAlterarAdicionalSemMudarTroca()
    {
        await using var db = await CriarAsync(15m, 1.50m);
        var troca = Item(1);
        troca.Modalidade = ModalidadeVenda.Troca;
        var r = await new VendaServico(db).PrepararItensAsync([Item(2), troca]);
        Assert.Null(r.Erro);
        Assert.Equal(48m, r.ValorTotal);
        Assert.Equal(0m, r.Itens[1].AdicionalUnitario);
    }

    [Fact]
    public async Task NaoAceitaPrecoNegociadoOuOfflineDesatualizado()
    {
        await using var db = await CriarAsync(15m);
        var item = Item(1);
        var servico = new VendaServico(db);
        item.PrecoNegociado = 15m;
        Assert.NotNull((await servico.PrepararItensAsync([item])).Erro);
        item.PrecoNegociado = null;
        item.PrecoUnitarioEsperado = 15m;
        Assert.NotNull((await servico.PrepararItensAsync([item])).Erro);
    }

    [Fact]
    public void RetornoImediatoNaoCompensaTrocaPendente()
    {
        var troca = Item(2);
        troca.Modalidade = ModalidadeVenda.Troca;
        var dto = new CriarVendaDto { Itens = [troca, Item(3)], VaziosDevolvidos = 1 };
        var r = EmprestimosDaVenda.Calcular(dto);
        Assert.Null(r.Erro);
        Assert.Equal(1, r.Pendentes[1]);
        dto.VaziosDevolvidos = 4;
        Assert.NotNull(EmprestimosDaVenda.Calcular(dto).Erro);
    }
}
