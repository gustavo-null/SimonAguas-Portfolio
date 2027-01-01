using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SimonAguas.API.Controllers;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class AssistenteImagensCsrfTestes
{
    [Theory]
    [InlineData("ausente", 400, 0)]
    [InlineData("invalido", 400, 0)]
    [InlineData("valido", 200, 1)]
    public async Task ValidaCsrfAntesDeExecutarOcr(
        string tipoToken,
        int statusEsperado,
        int chamadasEsperadas)
    {
        var extracao = new ExtracaoFalsa();

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = "Development"
            });

        builder.WebHost.UseTestServer();

        builder.Services
            .AddControllersWithViews(opcoes =>
            {
                opcoes.Filters.Add(
                    new AutoValidateAntiforgeryTokenAttribute());
            })
            .AddApplicationPart(
                typeof(AssistenteImagensController).Assembly);

        builder.Services.AddAntiforgery(opcoes =>
        {
            opcoes.HeaderName = "X-CSRF-TOKEN";
            opcoes.Cookie.Name = "__Host-SimonAguasPortfolio.Csrf";
            opcoes.Cookie.Path = "/";
            opcoes.Cookie.HttpOnly = true;
            opcoes.Cookie.SameSite = SameSiteMode.Strict;
            opcoes.Cookie.SecurePolicy =
                CookieSecurePolicy.Always;
        });

        builder.Services.AddSingleton<IExtracaoOcrAssistente>(
            extracao);

        await using var app = builder.Build();
        app.UseRouting();

        // Simula um usuário autenticado.
        // O filtro CSRF continua sendo executado pelo MVC.
        app.Use(async (contexto, proximo) =>
        {
            contexto.User = new ClaimsPrincipal(
                new ClaimsIdentity(
                    new[]
                    {
                        new Claim(
                            ClaimTypes.NameIdentifier,
                            "lucas-teste"),

                        new Claim(
                            ClaimTypes.Name,
                            "lucas")
                    },
                    "Teste"));

            await proximo();
        });

        // Endpoint exclusivo do servidor de testes.
        app.MapGet("/teste/csrf",
            (HttpContext contexto, IAntiforgery antiforgery) =>
            {
                var tokens =
                    antiforgery.GetAndStoreTokens(contexto);

                return Results.Text(tokens.RequestToken!);
            });

        app.UseAuthentication();
        app.UseAuthorization();

        app.MapControllers();

        await app.StartAsync();

        using var cliente = app.GetTestClient();

        cliente.BaseAddress =
            new Uri("https://localhost");

        using var respostaCsrf =
            await cliente.GetAsync("/teste/csrf");

        respostaCsrf.EnsureSuccessStatusCode();

        var token = await respostaCsrf.Content
            .ReadAsStringAsync();

        var cookie = respostaCsrf.Headers
            .GetValues("Set-Cookie")
            .Single()
            .Split(';')[0];

        using var requisicao = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/assistente/imagens/extrair");

        requisicao.Headers.TryAddWithoutValidation(
            "Cookie", cookie);

        if (tipoToken == "valido")
        {
            requisicao.Headers.Add(
                "X-CSRF-TOKEN", token);
        }
        else if (tipoToken == "invalido")
        {
            requisicao.Headers.Add(
                "X-CSRF-TOKEN", "token-invalido");
        }

        requisicao.Content =
            new ByteArrayContent(new byte[] { 1, 2, 3 });

        requisicao.Content.Headers.ContentType =
            new MediaTypeHeaderValue("image/png");

        using var resposta =
            await cliente.SendAsync(requisicao);

        Assert.Equal(
            (HttpStatusCode)statusEsperado,
            resposta.StatusCode);

        Assert.Equal(
            chamadasEsperadas,
            extracao.Chamadas);
    }

    private sealed class ExtracaoFalsa
        : IExtracaoOcrAssistente
    {
        private int _chamadas;

        public int Chamadas => _chamadas;

        public Task<ResultadoOcrAssistente> ExtrairAsync(
            Stream origem,
            CancellationToken token)
        {
            Interlocked.Increment(ref _chamadas);

            return Task.FromResult(
                new ResultadoOcrAssistente(
                    "Manda duas Demoágua de troca",
                    new ImagemValidadaAssistente(
                        "image/png",
                        100,
                        100,
                        "hash-teste")));
        }
    }
}