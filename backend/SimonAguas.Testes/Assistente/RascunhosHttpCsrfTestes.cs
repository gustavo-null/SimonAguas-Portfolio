using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimonAguas.API.Controllers;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class RascunhosHttpCsrfTestes
{
    [Theory]
    [InlineData("ausente", 400)]
    [InlineData("invalido", 400)]
    [InlineData("valido", 200)]
    [InlineData("campo_injetado", 400)]
    public async Task CriacaoExigeCsrfEContratoDeEntrada(string cenario, int status)
    {
        const string usuario = "funcionario-teste";
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var sessao = store.Rascunhos.GuardarInterpretacao(usuario, new InterpretacaoPedidoDto
        {
            Intencao = "registrar_venda",
            Itens = new() { new() { Produto = "Demoágua", Quantidade = 2, TipoVenda = "troca" } }
        }, null, null)!;

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development"
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddControllersWithViews(o =>
            o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()))
            .AddApplicationPart(typeof(AssistenteRascunhosController).Assembly);
        builder.Services.AddAntiforgery(o =>
        {
            o.HeaderName = "X-CSRF-TOKEN";
            o.Cookie.Name = "__Host-SimonAguasPortfolio.Csrf";
            o.Cookie.Path = "/";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        });
        var nomeBanco = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<SimonAguasContexto>(o => o.UseInMemoryDatabase(nomeBanco));
        builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        builder.Services.AddSingleton(store);
        builder.Services.AddScoped<VendaServico>();
        builder.Services.AddScoped<ConsultaClienteAssistenteServico>();
        builder.Services.AddScoped<PreparacaoItensAssistenteServico>();
        builder.Services.AddScoped<MontagemRascunhoVendaServico>();
        builder.Services.AddScoped<CadastroClienteAssistenteServico>();

        await using var app = builder.Build();
        app.UseRouting();
        app.Use(async (ctx, proximo) =>
        {
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, usuario), new Claim(ClaimTypes.Name, usuario)
            }, "Teste"));
            await proximo();
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/teste/csrf", (HttpContext ctx, IAntiforgery antiforgery) =>
            Results.Text(antiforgery.GetAndStoreTokens(ctx).RequestToken!));
        app.MapControllers();
        await app.StartAsync();

        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        using var respostaCsrf = await cliente.GetAsync("/teste/csrf");
        respostaCsrf.EnsureSuccessStatusCode();
        var token = await respostaCsrf.Content.ReadAsStringAsync();
        var cookie = respostaCsrf.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/assistente/rascunhos");
        requisicao.Headers.TryAddWithoutValidation("Cookie", cookie);
        if (cenario != "ausente")
            requisicao.Headers.Add("X-CSRF-TOKEN", cenario == "invalido" ? "token-invalido" : token);
        var corpo = "{\"interpretacaoId\":\"" + sessao.Id + "\"";
        if (cenario == "campo_injetado") corpo += ",\"intencaoValida\":true";
        requisicao.Content = new StringContent(corpo + "}", Encoding.UTF8, "application/json");

        using var resposta = await cliente.SendAsync(requisicao);
        Assert.Equal((HttpStatusCode)status, resposta.StatusCode);
        var atual = store.Rascunhos.Obter(usuario, sessao.Id)!;
        Assert.Equal(status == 200 ? 1L : 0L, atual.Versao);
        Assert.Equal(status == 200, atual.Rascunho is not null);
    }
}
