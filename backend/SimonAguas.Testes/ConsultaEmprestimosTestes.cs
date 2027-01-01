using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Emprestimos;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using Xunit;

namespace SimonAguas.Testes;

public class ConsultaEmprestimosTestes
{
    private static async Task<SimonAguasContexto> Abrir()
    {
        var db = new SimonAguasContexto(new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Clientes.Add(new Cliente { Id = 1, Nome = "Teste", Telefone = "88999990000" });
        db.Produtos.AddRange(new Produto { Id = 1, Nome = "Demoágua" },
            new Produto { Id = 2, Nome = "Testeágua", IdSincronizacao = Guid.NewGuid() });
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task PapelSemDataNaoCriaVenda()
    {
        await using var db = await Abrir();
        var s = new EmprestimoServico(db);
        var dto = new AnotacaoDto(Guid.NewGuid(), 1, 2, 3);
        Assert.Equal(201, (await s.AnotarAsync(dto)).Codigo);
        Assert.Equal(200, (await s.AnotarAsync(dto)).Codigo);
        Assert.Equal(409, (await s.AnotarAsync(dto with { Quantidade = 4 })).Codigo);
        var e = Assert.Single(await s.ListarAsync());
        Assert.Null(e.DataEmprestimo);
        Assert.Null(e.DiasEmprestado);
        Assert.Null(e.VendaId);
        Assert.Equal("88999990000", e.Telefone);
        Assert.False(await db.Vendas.AnyAsync());
    }

    [Fact]
    public async Task OrdenaEFiltra()
    {
        await using var db = await Abrir();
        var s = new EmprestimoServico(db);
        await s.AnotarAsync(new(Guid.NewGuid(), 1, 2, 2));
        await s.AnotarAsync(new(Guid.NewGuid(), 1, 1, 1, new DateOnly(2020, 2, 1)));
        var lista = await s.ListarAsync();
        Assert.Equal(2, lista.Count);
        Assert.Equal(1, lista[0].ProdutoId);
        Assert.Equal(2, Assert.Single(await s.ListarAsync(1, 2)).Saldo);
        Assert.Empty(await s.ListarAsync(2));
    }

    [Theory]
    [InlineData(99,1,1)]
    [InlineData(1,99,1)]
    [InlineData(1,1,0)]
    public async Task RecusaAnotacao(int cliente, int produto, int quantidade)
    {
        await using var db = await Abrir();
        var s = new EmprestimoServico(db);
        Assert.Equal(400, (await s.AnotarAsync(new(Guid.NewGuid(), cliente, produto, quantidade))).Codigo);
        Assert.Empty(await s.ListarAsync());
    }

    [Fact]
    public async Task RecusaDataFutura()
    {
        await using var db = await Abrir();
        var s = new EmprestimoServico(db);
        Assert.Equal(400, (await s.AnotarAsync(new(Guid.NewGuid(), 1, 1, 1, DateOnly.MaxValue))).Codigo);
    }

    [Fact]
    public async Task DevolucaoParcialTotalEReenvio()
    {
        await using var db = await Abrir();
        var s = new EmprestimoServico(db);
        var id = (await s.AnotarAsync(new(Guid.NewGuid(), 1, 2, 3))).EmprestimoId!.Value;
        var d = new DevolverDto(Guid.NewGuid(), 2, 1);
        Assert.Equal(201, (await s.DevolverAsync(id, d)).Codigo);
        Assert.Equal(2, Assert.Single(await s.ListarAsync()).Saldo);
        Assert.Equal(409, (await s.DevolverAsync(id, d with { Quantidade = 2 })).Codigo);
        Assert.Equal(201, (await s.DevolverAsync(id, new(Guid.NewGuid(), 2, 2))).Codigo);
        Assert.Equal(200, (await s.DevolverAsync(id, d)).Codigo);
        Assert.Empty(await s.ListarAsync());
        var e = Assert.Single(await s.ListarAsync(incluirEncerrados: true));
        Assert.Equal(2, e.Devolucoes.Count);
        Assert.Equal(3, e.QuantidadeDevolvida);
    }

    [Theory]
    [InlineData(1,1,400)]
    [InlineData(2,0,400)]
    [InlineData(2,3,409)]
    public async Task RecusaBaixaInvalida(int produto, int quantidade, int status)
    {
        await using var db = await Abrir();
        var s = new EmprestimoServico(db);
        var id = (await s.AnotarAsync(new(Guid.NewGuid(), 1, 2, 2))).EmprestimoId!.Value;
        Assert.Equal(status, (await s.DevolverAsync(id, new(Guid.NewGuid(), produto, quantidade))).Codigo);
        Assert.Equal(2, Assert.Single(await s.ListarAsync()).Saldo);
    }
}
