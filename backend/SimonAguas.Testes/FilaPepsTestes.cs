using SimonAguas.API.Servicos;
using Xunit;
using Entrada = SimonAguas.API.Servicos.FilaPeps.Entrada;
using Faixa = SimonAguas.API.Servicos.FilaPeps.Faixa;

namespace SimonAguas.Testes;

public sealed class FilaPepsTestes
{
    private static readonly DateTime Hoje = new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Ontem = Hoje.AddDays(-1);

    // A ordem de chegada dos dados não deve definir a ordem das baixas.
    private static Entrada[] Compras => [new(2, Hoje, 10, 13m), new(1, Ontem, 10, 11m)];

    [Fact]
    public void VendaQueCruzaDoisLotesCustaTrintaECincoReais()
    {
        var fila = new FilaPeps(Compras, [(11m, 8L)], Hoje);
        var partes = fila.Retirar(3);
        Assert.Equal<Faixa>([new(2, 11m), new(1, 13m)], partes);
        Assert.Equal(35m, partes.Sum(p => p.Custo * p.Quantidade));
    }

    [Fact]
    public void SegundoItemNaoReutilizaPrimeiroLote()
    {
        var fila = new FilaPeps(Compras, [(11m, 8L)], Hoje);
        fila.Retirar(3);
        Assert.Equal(new Faixa(9, 13m), Assert.Single(fila.Retirar(9)));
    }

    [Fact]
    public void EstoqueEsgotadoDeixaCustoDesconhecido()
    {
        var fila = new FilaPeps(Compras, [(11m, 8L)], Hoje);
        fila.Retirar(3);
        fila.Retirar(9);
        Assert.Equal(new Faixa(1, null), Assert.Single(fila.Retirar(1)));
    }

    [Fact]
    public void NovaVendaRespeitaBaixasAnteriores()
    {
        var fila = new FilaPeps(Compras, [(11m, 10L), (13m, 1L)], Hoje);
        Assert.Equal(new Faixa(1, 13m), Assert.Single(fila.Retirar(1)));
    }

    [Fact]
    public void AgrupaLotesConsecutivosDoMesmoCusto()
    {
        var fila = new FilaPeps(
            [new(4, Ontem, 20, 11m), new(5, Ontem, 10, 11m), new(7, Hoje, 10, 13m)],
            [(11m, 7L)], Hoje);
        Assert.Equal<Faixa>([new(23, 11m), new(1, 13m)], fila.Retirar(24));
    }

    [Fact]
    public void SomenteUnidadesSemCoberturaFicamSemCusto()
    {
        var fila = new FilaPeps(Compras, [(11m, 10L), (13m, 9L)], Hoje);
        Assert.Equal<Faixa>([new(1, 13m), new(2, null)], fila.Retirar(3));
    }

    [Fact]
    public void IgnoraCompraFutura()
    {
        var fila = new FilaPeps([new(3, Hoje.AddDays(1), 4, 15m)], [], Hoje);
        Assert.Equal(new Faixa(1, null), Assert.Single(fila.Retirar(1)));
    }

    [Fact]
    public void DesempataPorIdMesmoQuandoPrecoVoltaAoValorAntigo()
    {
        var fila = new FilaPeps(
            [new(5, Hoje, 3, 11m), new(3, Hoje, 2, 11m), new(4, Hoje, 1, 13m)],
            [(11m, 1L)], Hoje);
        Assert.Equal<Faixa>([new(1, 11m), new(1, 13m), new(2, 11m)], fila.Retirar(4));
    }

    [Fact]
    public void SaidasSemCustoReduzemSaldo()
    {
        var fila = new FilaPeps(Compras, [(null, 8L)], Hoje);
        Assert.Equal<Faixa>([new(2, 11m), new(1, 13m)], fila.Retirar(3));
    }

    [Fact]
    public void VendaAtrasadaPreservaBaixasConfirmadas()
    {
        var fila = new FilaPeps(Compras, [(11m, 10L), (13m, 1L)], Ontem);
        Assert.Equal(new Faixa(1, null), Assert.Single(fila.Retirar(1)));
    }

    [Fact]
    public void SemComprasNaoInventaCusto()
    {
        var fila = new FilaPeps([], [], Hoje);
        Assert.Equal(new Faixa(2, null), Assert.Single(fila.Retirar(2)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void QuantidadeInvalidaNaoConsomeEstoque(int quantidade)
    {
        var fila = new FilaPeps(Compras, [], Hoje);
        Assert.Throws<ArgumentOutOfRangeException>(() => fila.Retirar(quantidade));
        Assert.Equal(new Faixa(10, 11m), Assert.Single(fila.Retirar(10)));
    }

    [Fact]
    public void CustoZeroEDiferenteDeCustoDesconhecido()
    {
        var fila = new FilaPeps([new(1, Hoje, 1, 0m)], [], Hoje);
        Assert.Equal<Faixa>([new(1, 0m), new(1, null)], fila.Retirar(2));
    }
}
