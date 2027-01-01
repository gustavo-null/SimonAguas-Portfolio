using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using SimonAguas.API.Controllers;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class LimitesHttpSimonTestes
{
    // O endereço vem da rota APENAS neste host de teste. Na aplicação,
    // a política lê Connection.RemoteIpAddress, sem confiar nesse parâmetro.
    private static async Task<WebApplication> CriarServidorAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AdicionarLimitesHttpSimon();

        var app = builder.Build();
        app.UseRouting();
        app.Use(async (contexto, proximo) =>
        {
            var ip = contexto.Request.RouteValues["ip"]?.ToString();
            contexto.Connection.RemoteIpAddress = ip == "sem-ip"
                ? null : IPAddress.Parse(ip!);
            await proximo();
        });
        app.UseRateLimiter();

        app.MapGet("/teste/{ip}/login", () => Results.Ok()).RequireRateLimiting("login");
        app.MapGet("/teste/{ip}/assistente", () => Results.Ok()).RequireRateLimiting("assistente");
        app.MapGet("/teste/{ip}/assistente-outra-rota", () => Results.Ok())
            .RequireRateLimiting("assistente");
        app.MapGet("/teste/{ip}/ocr", () => Results.Ok()).RequireRateLimiting("assistente-ocr");
        app.MapGet("/teste/{ip}/senha", () => Results.Ok()).RequireRateLimiting("alterar-senha");

        await app.StartAsync();
        return app;
    }

    private static async Task<HttpStatusCode> ConsultarAsync(
        HttpClient cliente, string rota, string ip = "192.0.2.1")
    {
        using var resposta = await cliente.GetAsync($"/teste/{ip}/{rota}");
        return resposta.StatusCode;
    }

    [Theory]
    [InlineData("login", 10)]
    [InlineData("assistente", 20)]
    [InlineData("ocr", 6)]
    [InlineData("senha", 5)]
    public async Task BloqueiaExcedenteSemFilaEIsolaIps(string rota, int limite)
    {
        await using var app = await CriarServidorAsync();
        using var cliente = app.GetTestClient();

        for (var i = 0; i < limite; i++)
            Assert.Equal(HttpStatusCode.OK, await ConsultarAsync(cliente, rota));

        Assert.Equal(HttpStatusCode.TooManyRequests, await ConsultarAsync(cliente, rota));
        Assert.Equal(HttpStatusCode.TooManyRequests, await ConsultarAsync(cliente, rota));
        Assert.Equal(HttpStatusCode.OK, await ConsultarAsync(cliente, rota, "192.0.2.2"));
    }

    [Fact]
    public async Task RotasDaMesmaPoliticaCompartilhamLimite()
    {
        await using var app = await CriarServidorAsync();
        using var cliente = app.GetTestClient();

        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.OK, await ConsultarAsync(cliente, "assistente"));
            Assert.Equal(HttpStatusCode.OK, await ConsultarAsync(cliente, "assistente-outra-rota"));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests,
            await ConsultarAsync(cliente, "assistente-outra-rota"));
        Assert.Equal(HttpStatusCode.TooManyRequests,
            await ConsultarAsync(cliente, "assistente"));
    }

    [Fact]
    public async Task PoliticasDiferentesNaoCompartilhamCota()
    {
        await using var app = await CriarServidorAsync();
        using var cliente = app.GetTestClient();

        for (var i = 0; i < 6; i++)
            Assert.Equal(HttpStatusCode.OK, await ConsultarAsync(cliente, "ocr"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await ConsultarAsync(cliente, "ocr"));

        Assert.Equal(HttpStatusCode.OK, await ConsultarAsync(cliente, "assistente"));
        Assert.Equal(HttpStatusCode.OK, await ConsultarAsync(cliente, "login"));
        Assert.Equal(HttpStatusCode.OK, await ConsultarAsync(cliente, "senha"));
    }

    [Fact]
    public async Task SemEnderecoIpAindaTemLimite()
    {
        await using var app = await CriarServidorAsync();
        using var cliente = app.GetTestClient();

        for (var i = 0; i < 6; i++)
            Assert.Equal(HttpStatusCode.OK, await ConsultarAsync(cliente, "ocr", "sem-ip"));
        Assert.Equal(HttpStatusCode.TooManyRequests,
            await ConsultarAsync(cliente, "ocr", "sem-ip"));
    }

    [Theory]
    [InlineData(typeof(AssistenteController), "assistente")]
    [InlineData(typeof(AssistenteImagensController), "assistente-ocr")]
    [InlineData(typeof(AssistenteRascunhosController), "assistente")]
    [InlineData(typeof(AssistenteRecuperacaoVendaController), "assistente")]
    [InlineData(typeof(AssistenteQuitacoesController), "assistente")]
    [InlineData(typeof(AssistenteDevolucoesController), "assistente")]
    public void ControllersReaisMantemPoliticaAutorizacaoESemCache(Type controller, string politica)
    {
        var limite = controller.GetCustomAttribute<EnableRateLimitingAttribute>();
        Assert.NotNull(limite);
        Assert.Equal(politica, limite.PolicyName);
        Assert.NotNull(controller.GetCustomAttribute<AuthorizeAttribute>());
        Assert.Null(controller.GetCustomAttribute<AllowAnonymousAttribute>());
        var cache = controller.GetCustomAttribute<ResponseCacheAttribute>();
        Assert.NotNull(cache);
        Assert.True(cache.NoStore);
        Assert.Equal(ResponseCacheLocation.None, cache.Location);

        foreach (var metodo in controller.GetMethods(
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            Assert.Null(metodo.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.Null(metodo.GetCustomAttribute<DisableRateLimitingAttribute>());
        }
    }
}
