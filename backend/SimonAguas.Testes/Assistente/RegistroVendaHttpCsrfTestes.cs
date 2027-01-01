using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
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

public sealed class RegistroVendaHttpCsrfTestes
{
    private const string Dono = "funcionario-teste";

    [Theory]
    [InlineData("nao_autenticado", 401)]
    [InlineData("csrf_ausente", 400)]
    [InlineData("csrf_invalido", 400)]
    [InlineData("sem_confirmacao", 400)]
    [InlineData("campo_injetado", 400)]
    [InlineData("outro_usuario", 404)]
    [InlineData("versao_incorreta", 409)]
    [InlineData("rascunho_incompleto", 400)]
    public async Task RegistroRecusaRequisicoesInvalidas(
        string cenario,
        int statusEsperado)
    {
        using var store = new PreviaHttpAssistenteServico(
            TimeProvider.System);

        var sessao = store.Rascunhos.GuardarInterpretacao(
            Dono,
            new InterpretacaoPedidoDto
            {
                Intencao = "registrar_venda",

                Itens = new()
                {
                    new()
                    {
                        Produto = "Demoágua",
                        Quantidade = 2,
                        TipoVenda = "troca"
                    }
                }
            },
            2,
            0)!;

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = "Development"
            });

        builder.WebHost.UseTestServer();

        builder.Services
            .AddControllersWithViews(o =>
                o.Filters.Add(
                    new AutoValidateAntiforgeryTokenAttribute()))
            .AddApplicationPart(
                typeof(AssistenteRascunhosController).Assembly);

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

        builder.Services.AddDbContext<SimonAguasContexto>(
            o => o.UseInMemoryDatabase(nomeBanco));

        builder.Services
            .AddIdentity<IdentityUser, IdentityRole>()
            .AddEntityFrameworkStores<SimonAguasContexto>();

        builder.Services.ConfigureApplicationCookie(o =>
        {
            o.Events.OnRedirectToLogin = contexto =>
            {
                contexto.Response.StatusCode =
                    StatusCodes.Status401Unauthorized;

                return Task.CompletedTask;
            };

            o.Events.OnRedirectToAccessDenied = contexto =>
            {
                contexto.Response.StatusCode =
                    StatusCodes.Status403Forbidden;

                return Task.CompletedTask;
            };
        });

        builder.Services.AddSingleton(new UsuariosAutorizados(null,
            true));
        builder.Services.AddHttpContextAccessor();

        builder.Services.AddSingleton<TimeProvider>(
            TimeProvider.System);

        builder.Services.AddSingleton(store);

        builder.Services.AddScoped<VendaServico>();

        builder.Services
            .AddScoped<ConsultaClienteAssistenteServico>();

        builder.Services
            .AddScoped<PreparacaoItensAssistenteServico>();

        builder.Services
            .AddScoped<MontagemRascunhoVendaServico>();

        builder.Services
            .AddScoped<CadastroClienteAssistenteServico>();

        builder.Services
            .AddScoped<PreparacaoRegistroVendaAssistenteServico>();

        builder.Services
            .AddScoped<RegistroVendaAssistenteServico>();

        await using var app = builder.Build();

        app.UseRouting();

        app.UseAuthentication();

        // Identidade simulada exclusivamente para
        // testar as barreiras HTTP do controller.
        app.Use(async (ctx, proximo) =>
        {
            if (cenario != "nao_autenticado")
            {
                var usuario = cenario == "outro_usuario"
                    ? "outro-funcionario"
                    : Dono;

                ctx.User = new ClaimsPrincipal(
                    new ClaimsIdentity(
                        new[]
                        {
                            new Claim(
                                ClaimTypes.NameIdentifier,
                                usuario),

                            new Claim(
                                ClaimTypes.Name,
                                usuario)
                        },
                        "Teste"));
            }

            await proximo();
        });

        app.UseAuthorization();

        app.MapGet(
            "/teste/csrf",
            (HttpContext ctx, IAntiforgery antiforgery) =>
                Results.Text(
                    antiforgery
                        .GetAndStoreTokens(ctx)
                        .RequestToken!));

        app.MapControllers();

        await app.StartAsync();

        using var cliente = app.GetTestClient();

        cliente.BaseAddress =
            new Uri("https://localhost");

        using var respostaCsrf =
            await cliente.GetAsync("/teste/csrf");

        respostaCsrf.EnsureSuccessStatusCode();

        var token =
            await respostaCsrf.Content.ReadAsStringAsync();

        var cookie = respostaCsrf.Headers
            .GetValues("Set-Cookie")
            .Single()
            .Split(';')[0];

        using var requisicao = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/assistente/vendas/registrar");

        requisicao.Headers.TryAddWithoutValidation(
            "Cookie",
            cookie);

        if (cenario != "csrf_ausente")
        {
            requisicao.Headers.Add(
                "X-CSRF-TOKEN",
                cenario == "csrf_invalido"
                    ? "token-invalido"
                    : token);
        }

        var corpo = new Dictionary<string, object>
        {
            ["rascunhoId"] = sessao.Id,

            ["versao"] = cenario == "versao_incorreta"
                ? sessao.Versao + 1
                : sessao.Versao,

            ["confirmado"] =
                cenario != "sem_confirmacao"
        };

        if (cenario == "campo_injetado")
        {
            corpo["valorTotal"] = 0.01m;
        }

        requisicao.Content = new StringContent(
            JsonSerializer.Serialize(corpo),
            Encoding.UTF8,
            "application/json");

        using var resposta =
            await cliente.SendAsync(requisicao);

        Assert.Equal(
            (HttpStatusCode)statusEsperado,
            resposta.StatusCode);

        // Nenhuma tentativa inválida pode remover,
        // modificar ou consumir o rascunho.
        var atual = store.Rascunhos.Obter(
            Dono,
            sessao.Id);

        Assert.NotNull(atual);
        Assert.Equal(sessao.Versao, atual.Versao);
        Assert.Null(atual.Rascunho);

        // A reserva também deve estar liberada.
        Assert.Equal(
            ResultadoAlteracaoRascunho.Ok,
            store.Rascunhos.ReservarVenda(
                Dono,
                sessao.Id,
                sessao.Versao,
                out _));

        store.Rascunhos.LiberarVenda(sessao.Id);

        // Nenhum registro comercial pode ser criado.
        await using var escopo =
            app.Services.CreateAsyncScope();

        var banco = escopo.ServiceProvider
            .GetRequiredService<SimonAguasContexto>();

        Assert.Equal(0, await banco.Vendas.CountAsync());

        Assert.Equal(0, await banco.Pagamentos.CountAsync());

        Assert.Equal(0, await banco.ContasReceber.CountAsync());

        Assert.Equal(0, await banco.ItensVenda.CountAsync());

        Assert.Equal(
            0,
            await banco.MovimentacoesEstoque.CountAsync());
    }
}