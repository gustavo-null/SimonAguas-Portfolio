using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Despesas;
using SimonAguas.API.DTOs.Estoque;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using Xunit;

namespace SimonAguas.Testes;

public sealed class ReenvioDataTestes
{
    private static readonly DateTimeOffset Inicio =
        new DateTimeOffset(2026,12,28,10,0,0,TimeSpan.FromHours(-3)).AddTicks(1234567);

    private static DateTimeOffset? Data(string caso) => caso switch
    {
        "omitida" => null,
        "fuso" => Inicio.ToUniversalTime(),
        "precisao" => Inicio.AddTicks(-7),
        _ => Inicio.AddTicks(10)
    };

    private static SimonAguasContexto Novo() => new(new DbContextOptionsBuilder<SimonAguasContexto>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Theory]
    [InlineData("omitida", true)]
    [InlineData("fuso", true)]
    [InlineData("precisao", true)]
    [InlineData("alterada", false)]
    public async Task ReenvioDespesa(string caso, bool aceito)
    {
        await using var db = Novo();
        db.CategoriasDespesa.Add(new CategoriaDespesa { Id = 1, Nome = "Manutenção",
            IdSincronizacao = Guid.NewGuid(), Ativo = true });
        await db.SaveChangesAsync();
        var dto = new CriarDespesaDto { IdSincronizacao = Guid.NewGuid(), CategoriaDespesaId = 1,
            Valor = 50m, Descricao = "Teste de data", DataDespesa = Inicio };
        var servico = new DespesaServico(db);
        Assert.Null((await servico.RegistrarAsync(dto)).Erro);
        db.ChangeTracker.Clear();
        dto.DataDespesa = Data(caso);
        var r = await servico.RegistrarAsync(dto);
        Assert.Equal(aceito, r.JaExistia);
        Assert.Equal(aceito, r.Erro == null);
        Assert.Equal(Inicio.UtcDateTime.Ticks - 7, (await db.Despesas.SingleAsync()).DataDespesa.Ticks);
    }

    [Theory]
    [InlineData("omitida", true)]
    [InlineData("fuso", true)]
    [InlineData("precisao", true)]
    [InlineData("alterada", false)]
    public async Task ReenvioCompra(string caso, bool aceito)
    {
        await using var db = Novo();
        db.CategoriasDespesa.Add(new CategoriaDespesa { Id = 1, Nome = "Compra de água",
            IdSincronizacao = Guid.NewGuid(), Ativo = true });
        db.Produtos.Add(new Produto { Id = 1, IdSincronizacao = Guid.NewGuid(), Ativo = true,
            ControlaEstoque = true, Nome = "Testeágua", PrecoTroca = 15m });
        await db.SaveChangesAsync();
        var dto = new RegistrarEntradaDto { IdSincronizacao = Guid.NewGuid(), ProdutoId = 1,
            Quantidade = 2, CustoUnitario = 11m, DataMovimentacao = Inicio };
        var servico = new EstoqueServico(db);
        Assert.Null((await servico.RegistrarEntradaAsync(dto)).Erro);
        db.ChangeTracker.Clear();
        dto.DataMovimentacao = Data(caso);
        var r = await servico.RegistrarEntradaAsync(dto);
        Assert.Equal(aceito, r.JaExistia);
        Assert.Equal(aceito, r.Erro == null);
        Assert.Equal(22m, (await db.Despesas.SingleAsync()).Valor);
        Assert.Equal(Inicio.UtcDateTime.Ticks - 7, (await db.MovimentacoesEstoque.SingleAsync()).DataMovimentacao.Ticks);
    }
}
