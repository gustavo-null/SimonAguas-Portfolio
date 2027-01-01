using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.Modelos;
using Xunit;

namespace SimonAguas.Testes;

public class EmprestimosGarrafaoTestes
{
    private static readonly DateTime Dia = new(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc);
    private static EmprestimoGarrafao Novo() => new(Guid.NewGuid(), 1, 2, 3, Dia);

    [Fact]
    public void AceitaAnotacaoSemVendaNemData()
    {
        var e = new EmprestimoGarrafao(Guid.NewGuid(), 1, 2, 3, null);
        Assert.Null(e.Venda);
        Assert.Null(e.DataEmprestimo);
        Assert.Equal(3, e.Saldo);
    }

    [Fact]
    public void AceitaDevolucaoParcialETotalSemPrazo()
    {
        var e = Novo();
        e.Devolver(Guid.NewGuid(), 2, 1, Dia.AddDays(30));
        Assert.Equal(2, e.Saldo);
        e.Devolver(Guid.NewGuid(), 2, 2, Dia.AddYears(1));
        Assert.Equal(0, e.Saldo);
        Assert.Equal(3, e.Devolucoes.Sum(d => d.Quantidade));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    [InlineData(2, -1)]
    [InlineData(2, 4)]
    public void RecusaMarcaOuQuantidadeInvalida(int produto, int quantidade)
    {
        var e = Novo();
        Assert.Throws<ArgumentException>(() => e.Devolver(Guid.NewGuid(), produto, quantidade, Dia));
        Assert.Equal(3, e.Saldo);
        Assert.Empty(e.Devolucoes);
    }

    [Fact]
    public void RecusaChaveRepetidaSemBaixarDuasVezes()
    {
        var e = Novo();
        var chave = Guid.NewGuid();
        e.Devolver(chave, 2, 1, Dia);
        Assert.Throws<ArgumentException>(() => e.Devolver(chave, 2, 1, Dia));
        Assert.Equal(2, e.Saldo);
    }

    [Fact]
    public void RecusaDataAnteriorAoEmprestimo()
    {
        var e = Novo();
        Assert.Throws<ArgumentException>(() => e.Devolver(Guid.NewGuid(), 2, 1, Dia.AddMinutes(-1)));
    }

    [Fact]
    public void RecusaVendaDeOutroCliente()
    {
        var venda = new Venda { ClienteId = 5 };
        Assert.Throws<ArgumentException>(() => new EmprestimoGarrafao(Guid.NewGuid(), 1, 2, 3, Dia, venda));
    }

    [Fact]
    public async Task DuasSessoesNaoPodemSobrescreverOMesmoSaldo()
    {
        var opcoes = new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var a = new SimonAguasContexto(opcoes);
        await using var b = new SimonAguasContexto(opcoes);
        var original = Novo();
        a.EmprestimosGarrafao.Add(original);
        await a.SaveChangesAsync();
        var copia = await b.EmprestimosGarrafao.SingleAsync();
        original.Devolver(Guid.NewGuid(), 2, 2, Dia);
        await a.SaveChangesAsync();
        // InMemory detecta concorrência, mas não desfaz inserções.
        // O teste MySQL verifica o histórico após o conflito, em outra conexão.
        a.ChangeTracker.Clear();
        var antes = await a.EmprestimosGarrafao.Include(x => x.Devolucoes).SingleAsync();
        Assert.Single(antes.Devolucoes);
        Assert.Equal(1, antes.Saldo);

        copia.Devolver(Guid.NewGuid(), 2, 2, Dia);
        var erro = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => b.SaveChangesAsync());
        Assert.Contains(erro.Entries, x => x.Entity is EmprestimoGarrafao);
        await using var leitura = new SimonAguasContexto(opcoes);
        var saldo = await leitura.EmprestimosGarrafao.Select(x => x.Saldo).SingleAsync();
        Assert.Equal(1, saldo);
    }
}
