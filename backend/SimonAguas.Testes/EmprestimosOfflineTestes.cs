using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Controllers;
using SimonAguas.API.Dados;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using Xunit;

namespace SimonAguas.Testes;

public sealed class EmprestimosOfflineTestes
{
    private static SimonAguasContexto Abrir() => new(new DbContextOptionsBuilder<SimonAguasContexto>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static DevolucaoOfflineDto Baixa(Guid origem) => new(Guid.NewGuid(), 1, 2, 1, 2,
        DateTimeOffset.UtcNow.AddHours(-1), EmprestimoIdSincronizacao: origem);

    [Theory]
    [InlineData("semChave")]
    [InlineData("semOrigem")]
    [InlineData("duasOrigens")]
    [InlineData("semData")]
    [InlineData("futuro")]
    [InlineData("semSaldo")]
    [InlineData("zero")]
    public async Task RecusaDadosInvalidos(string caso)
    {
        await using var db = Abrir();
        var c = new SincronizacaoEmprestimosController(db, new EmprestimoServico(db));
        var d = Baixa(Guid.NewGuid());
        d = caso switch
        {
            "semChave" => d with { IdSincronizacao = Guid.Empty },
            "semOrigem" => d with { EmprestimoIdSincronizacao = null },
            "duasOrigens" => d with { VendaIdSincronizacao = Guid.NewGuid() },
            "semData" => d with { DataDevolucao = null },
            "futuro" => d with { DataDevolucao = DateTimeOffset.UtcNow.AddDays(1) },
            "semSaldo" => d with { SaldoEsperado = 0 },
            _ => d with { Quantidade = 0 }
        };
        Assert.IsType<BadRequestObjectResult>(await c.Devolver(d));
    }

    [Theory]
    [InlineData(1,1,2)]
    [InlineData(2,2,2)]
    [InlineData(1,2,3)]
    public async Task NaoBaixaComDadosDivergentes(int cliente, int produto, int saldo)
    {
        await using var db = Abrir();
        var e = new EmprestimoGarrafao(Guid.NewGuid(), 1, 2, 2, null);
        db.EmprestimosGarrafao.Add(e);
        await db.SaveChangesAsync();
        var c = new SincronizacaoEmprestimosController(db, new EmprestimoServico(db));
        var r = await c.Devolver(Baixa(e.IdSincronizacao) with
            { ClienteId = cliente, ProdutoId = produto, SaldoEsperado = saldo });
        Assert.Equal(409, Assert.IsAssignableFrom<ObjectResult>(r).StatusCode);
        Assert.Equal(2, e.Saldo);
        Assert.False(await db.DevolucoesGarrafao.AnyAsync());
    }
}
