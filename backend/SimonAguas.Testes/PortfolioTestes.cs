using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using Xunit;

namespace SimonAguas.Testes;

public class PortfolioTestes
{
    [Theory]
    [InlineData("Server=localhost;Port=3306;Database=railway;User ID=demo;")]
    [InlineData("Server=database.example.invalid;Database=simon_aguas_portfolio;User ID=demo;")]
    [InlineData("Server=127.0.0.1;Port=54321;Database=simon_aguas_portfolio;User ID=demo;")]
    public void BloqueiaDestinoIncompativel(string conexao) =>
        Assert.Throws<InvalidOperationException>(() => BancoPortfolio.Validar(conexao));

    [Fact]
    public void AceitaBancoDemoLocal() =>
        BancoPortfolio.Validar("Server=127.0.0.1;Port=3306;Database=simon_aguas_portfolio;User ID=demo;");

    [Fact]
    public async Task CargaFicticiaNaoDuplicaNemInsereTelefones()
    {
        var opcoes = new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var banco = new SimonAguasContexto(opcoes);
        Assert.True(await DadosDemonstracao.CriarAsync(banco));
        Assert.False(await DadosDemonstracao.CriarAsync(banco));
        Assert.Equal(2, await banco.Clientes.CountAsync());
        Assert.Equal(2, await banco.Produtos.CountAsync());
        Assert.Equal(3, await banco.CategoriasDespesa.CountAsync());
        Assert.All(await banco.Clientes.ToListAsync(), c => Assert.Null(c.Telefone));
        Assert.Empty(await banco.Vendas.ToListAsync());
    }
}
