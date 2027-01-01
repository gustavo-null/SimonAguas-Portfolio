using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using SimonAguas.API.Controllers;
using SimonAguas.API.Dados;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;
using Admin = SimonAguas.API.Controllers.AssistenteAdministracaoController;

namespace SimonAguas.Testes.Assistente;

public sealed class AdministracaoAssistenteTestes
{
    private sealed class Ambiente : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Testes";
        public string EnvironmentName { get; set; } = "Production";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static SimonAguasContexto Banco()
    {
        var banco = new SimonAguasContexto(new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        banco.Database.EnsureCreated();
        banco.Clientes.Add(new Cliente { Id = 1, Nome = "João Fictício",
            Telefone = "88900000001", IdSincronizacao = Guid.NewGuid() });
        banco.Produtos.Add(new Produto { Id = 1, Nome = "Demoágua",
            PrecoTroca = 6m, PrecoCompleto = 26m, AdicionalTransferencia = 1m,
            IdSincronizacao = Guid.NewGuid() });
        banco.Vendas.Add(new Venda { Id = 1, ClienteId = 1, ValorTotal = 12m,
            IdSincronizacao = Guid.NewGuid(), Itens = new()
            {
                new ItemVenda { ProdutoId = 1, Quantidade = 2, PrecoUnitario = 6m,
                    IdSincronizacao = Guid.NewGuid() }
            }});
        banco.SaveChanges();
        banco.ChangeTracker.Clear();
        return banco;
    }

    private static Admin Controlador(SimonAguasContexto banco, IDataProtectionProvider chaves,
        string? usuario = "funcionario-1", bool habilitado = true)
    {
        var cadastro = new CadastroClienteAssistenteServico(banco, new ConsultaClienteAssistenteServico(banco));
        var registro = new RegistroClienteAssistenteServico(banco, cadastro, new ClienteCadastroServico(banco));
        return new Admin(banco, cadastro, registro, new Ambiente(),
            Options.Create(new ConfiguracaoAcessoAssistente { HabilitadoEmProducao = habilitado }), chaves)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(usuario is null ? new ClaimsIdentity() :
                        new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, usuario) }, "teste"))
                }
            }
        };
    }

    private static JsonElement Json(IActionResult r) =>
        JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(r).Value,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
    private static string Token(IActionResult r) => Json(r).GetProperty("revisao").GetString()!;
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task LotePercentualRequerConfirmacaoEReenvioNaoReajustaNovamente()
    {
        await using var banco = Banco();
        banco.Produtos.Add(new Produto { Id = 2, Nome = "Testeágua", PrecoTroca = 7.25m,
            AdicionalTransferencia = 1m, IdSincronizacao = Guid.NewGuid() });
        await banco.SaveChangesAsync();
        var chaves = new EphemeralDataProtectionProvider();
        var a = Controlador(banco, chaves);
        var token = Token(await a.RevisarLote(new("todos", null, "troca", "percentual", 10m), Ct));
        Assert.Equal(6m, (await banco.Produtos.FindAsync(1))!.PrecoTroca);
        Assert.IsType<BadRequestObjectResult>(await a.ConfirmarLote(new(token, false), Ct));
        Assert.IsType<BadRequestObjectResult>(await Controlador(banco, chaves, "outra")
            .ConfirmarLote(new(token, true), Ct));
        Assert.Equal("atualizado", Json(await a.ConfirmarLote(new(token, true), Ct)).GetProperty("situacao").GetString());
        Assert.Equal("ja_corresponde", Json(await a.ConfirmarLote(new(token, true), Ct)).GetProperty("situacao").GetString());
        Assert.Equal(6.60m, (await banco.Produtos.FindAsync(1))!.PrecoTroca);
        Assert.Equal(7.98m, (await banco.Produtos.FindAsync(2))!.PrecoTroca);
        Assert.Equal(12m, (await banco.Vendas.SingleAsync()).ValorTotal);
    }

    [Fact]
    public async Task LoteInvalidaTodoReajusteSeCatalogoOuPrecoMudou()
    {
        await using var banco = Banco();
        banco.Produtos.Add(new Produto { Id = 2, Nome = "Testeágua", PrecoTroca = 7m,
            AdicionalTransferencia = 1m, IdSincronizacao = Guid.NewGuid() });
        await banco.SaveChangesAsync();
        var a = Controlador(banco, new EphemeralDataProtectionProvider());
        var token = Token(await a.RevisarLote(new("todos", null, "troca", "somar", 1m), Ct));
        var p = (await banco.Produtos.FindAsync(2))!;
        p.PrecoTroca = 9m;
        await banco.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await a.ConfirmarLote(new(token, true), Ct));
        Assert.Equal(6m, (await banco.Produtos.FindAsync(1))!.PrecoTroca);
        Assert.Equal(9m, p.PrecoTroca);
        Assert.IsType<BadRequestObjectResult>(await a.RevisarLote(new("todos", null, "completo", "fixar", 30m), Ct));
        Assert.IsType<BadRequestObjectResult>(await a.RevisarLote(new("todos", null, "troca", "somar", -8m), Ct));
    }

    [Fact]
    public async Task ReajusteRequerConfirmacaoVinculadaAContaEPreservaVendaExistente()
    {
        await using var banco = Banco();
        var chaves = new EphemeralDataProtectionProvider();
        var a = Controlador(banco, chaves);
        var token = Token(await a.RevisarPreco(new(1, "troca", 7.50m), Ct));
        Assert.Equal(6m, (await banco.Produtos.FindAsync(1))!.PrecoTroca);
        Assert.IsType<BadRequestObjectResult>(await a.ConfirmarPreco(new(token, false), Ct));
        Assert.IsType<BadRequestObjectResult>(await Controlador(banco, chaves, "outra-conta")
            .ConfirmarPreco(new(token, true), Ct));
        Assert.IsType<BadRequestObjectResult>(await a.ConfirmarCliente(new(token, true), Ct));
        Assert.Equal(6m, (await banco.Produtos.FindAsync(1))!.PrecoTroca);
        Assert.Equal("atualizado", Json(await a.ConfirmarPreco(new(token, true), Ct)).GetProperty("situacao").GetString());
        Assert.Equal("ja_corresponde", Json(await a.ConfirmarPreco(new(token, true), Ct)).GetProperty("situacao").GetString());
        var produto = (await banco.Produtos.FindAsync(1))!;
        Assert.Equal(7.50m, produto.PrecoTroca);
        Assert.Equal(26m, produto.PrecoCompleto!.Value);
        Assert.Equal(1m, produto.AdicionalTransferencia);
        Assert.Equal(12m, (await banco.Vendas.SingleAsync()).ValorTotal);
        Assert.Equal(6m, (await banco.ItensVenda.SingleAsync()).PrecoUnitario);
    }

    [Fact]
    public async Task RevisaoAntigaNaoSobrescreveReajusteMaisRecente()
    {
        await using var banco = Banco();
        var a = Controlador(banco, new EphemeralDataProtectionProvider());
        var antiga = Token(await a.RevisarPreco(new(1, "troca", 7m), Ct));
        var recente = Token(await a.RevisarPreco(new(1, "completo", 30m), Ct));
        await a.ConfirmarPreco(new(recente, true), Ct);
        Assert.IsType<ConflictObjectResult>(await a.ConfirmarPreco(new(antiga, true), Ct));
        Assert.Equal(6m, (await banco.Produtos.FindAsync(1))!.PrecoTroca);
        Assert.Equal(30m, (await banco.Produtos.FindAsync(1))!.PrecoCompleto);
    }

    [Theory]
    [InlineData("troca", 0)]
    [InlineData("troca", -1)]
    [InlineData("troca", 6.123)]
    [InlineData("desconhecida", 7)]
    public async Task PrecoInvalido(string modalidade, double valor)
    {
        await using var banco = Banco();
        var a = Controlador(banco, new EphemeralDataProtectionProvider());
        Assert.IsType<BadRequestObjectResult>(await a.RevisarPreco(new(1, modalidade, (decimal)valor), Ct));
    }

    [Fact]
    public async Task NaoTransformaPrecoNegociadoEmFixo()
    {
        await using var banco = Banco();
        var a = Controlador(banco, new EphemeralDataProtectionProvider());
        var produto = (await banco.Produtos.FindAsync(1))!;
        produto.PrecoCompleto = null;
        await banco.SaveChangesAsync();
        Assert.IsType<BadRequestObjectResult>(await a.RevisarPreco(new(1, "completo", 30m), Ct));
    }

    [Fact]
    public async Task CadastroNaoGravaNaRevisaoEReenvioNaoDuplica()
    {
        await using var banco = Banco();
        var a = Controlador(banco, new EphemeralDataProtectionProvider());
        var token = Token(await a.RevisarCliente(new("Lara Demonstração", "88900000009", null, null), Ct));
        Assert.Equal(1, await banco.Clientes.CountAsync());
        Assert.IsType<BadRequestObjectResult>(await a.ConfirmarCliente(new(token, false), Ct));
        Assert.Equal("cadastrado", Json(await a.ConfirmarCliente(new(token, true), Ct)).GetProperty("situacao").GetString());
        Assert.Equal("ja_cadastrado", Json(await a.ConfirmarCliente(new(token, true), Ct)).GetProperty("situacao").GetString());
        Assert.Equal(2, await banco.Clientes.CountAsync());
        var duplicado = Json(await a.RevisarCliente(new("Lara Demonstracao", "88900000009", null, null), Ct));
        Assert.False(duplicado.GetProperty("revisaoCompleta").GetBoolean());
        Assert.Equal(JsonValueKind.Null, duplicado.GetProperty("revisao").ValueKind);
    }

    [Fact]
    public async Task EdicaoConfirmaCadastroSelecionadoENaoCriaOutro()
    {
        await using var banco = Banco();
        var a = Controlador(banco, new EphemeralDataProtectionProvider());
        var token = Token(await a.RevisarEdicaoCliente(new(1, "João Fictício", "88900000001", "Rua Exemplo", null), Ct));
        Assert.Null((await banco.Clientes.FindAsync(1))!.Endereco);
        Assert.IsType<BadRequestObjectResult>(await a.ConfirmarEdicaoCliente(new(token, false), Ct));
        Assert.Equal("atualizado", Json(await a.ConfirmarEdicaoCliente(new(token, true), Ct)).GetProperty("situacao").GetString());
        Assert.Equal("ja_corresponde", Json(await a.ConfirmarEdicaoCliente(new(token, true), Ct)).GetProperty("situacao").GetString());
        Assert.Equal("Rua Exemplo", (await banco.Clientes.FindAsync(1))!.Endereco);
        Assert.Equal(1, await banco.Clientes.CountAsync());
        Assert.Equal(1, (await banco.Vendas.SingleAsync()).ClienteId);
    }

    [Fact]
    public async Task AssistenteDesabilitadoOuSemIdentidadeNaoPodePrepararOperacao()
    {
        await using var banco = Banco();
        var chaves = new EphemeralDataProtectionProvider();
        Assert.IsType<NotFoundResult>(await Controlador(banco, chaves, habilitado: false)
            .RevisarPreco(new(1, "troca", 7m), Ct));
        Assert.IsType<UnauthorizedResult>(await Controlador(banco, chaves, usuario: null)
            .RevisarCliente(new("Lara Demonstração", null, null, null), Ct));
    }
}
