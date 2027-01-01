using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Emprestimos;
using SimonAguas.API.Servicos;

internal static class TesteDevolucoes
{
    public static async Task ExecutarAsync(DbContextOptions<SimonAguasContexto> opcoes)
    {
        await using var db = new SimonAguasContexto(opcoes);
        var s = new EmprestimoServico(db);
        int cliente = await db.Clientes.Select(c => c.Id).FirstAsync();
        int produto = await db.Produtos.Where(p => p.Nome == "Demoágua").Select(p => p.Id).SingleAsync();
        var data = new DateOnly(2020, 1, 10);
        var papel = new AnotacaoDto(Guid.NewGuid(), cliente, produto, 3, data);
        var r = await s.AnotarAsync(papel);
        if (r.Codigo != 201 || r.EmprestimoId is not int id)
            throw new InvalidOperationException("Falha na anotação");
        var primeira = new DevolverDto(Guid.NewGuid(), produto, 1,
            new DateTimeOffset(2020, 1, 11, 12, 0, 0, TimeSpan.FromHours(-3)));
        if ((await s.DevolverAsync(id, primeira)).Codigo != 201)
            throw new InvalidOperationException("Falha na devolução parcial");
        await using var outro = new SimonAguasContexto(opcoes);
        var t = new EmprestimoServico(outro);
        if ((await t.AnotarAsync(papel)).Codigo != 200 ||
            (await t.DevolverAsync(id, primeira)).Codigo != 200 ||
            (await t.DevolverAsync(id, primeira with { Quantidade = 2 })).Codigo != 409)
            throw new InvalidOperationException("Falha no reenvio");
        var parcial = (await t.ListarAsync(cliente, produto)).Single(x => x.Id == id);
        if (parcial.Saldo != 2 || parcial.DataEmprestimo != data || parcial.Devolucoes.Count != 1)
            throw new InvalidOperationException("Histórico parcial incorreto");
        if ((await t.DevolverAsync(id, new(Guid.NewGuid(), produto, 2))).Codigo != 201 ||
            (await t.ListarAsync(id: id)).Count != 0)
            throw new InvalidOperationException("Falha na devolução total");
        var final = (await t.ListarAsync(id: id, incluirEncerrados: true)).Single();
        if (!final.Encerrado || final.Devolucoes.Count != 2 || final.VendaId != null)
            throw new InvalidOperationException("Histórico final incorreto");
        Console.WriteLine("OK - Anotação antiga, filtros, reenvio, devoluções e histórico no MySQL");
    }
}
