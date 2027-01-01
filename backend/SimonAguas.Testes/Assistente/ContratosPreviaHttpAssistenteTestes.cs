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
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class ContratosPreviaHttpAssistenteTestes
{
    private const string Dono = "funcionario-teste";
    private const string Rota = "/api/assistente/previas";
    private const string Texto = """
        Aqui é Luiza Fictícia.
        Telefone (88) 90000-0002
        Manda duas Demoágua de troca
        Entrega na Rua das Flores, 85
        Amanhã eu pago no Pix
        """;

    private sealed class IaFalsa : IServicoInteligenciaArtificial
    {
        public int Chamadas { get; private set; }

        public Task<string> GerarRespostaAsync(string instrucao, string mensagem,
            CancellationToken cancellationToken = default, bool retornarJson = false)
        {
            Chamadas++;
            return Task.FromResult(JsonSerializer.Serialize(new InterpretacaoPedidoDto
            {
                Intencao = "registrar_venda",
                Itens = new() { new() { Produto = "Demoágua", Quantidade = 2, TipoVenda = "troca" } },
                ModalidadeRecebimento = "entrega",
                FormaPagamento = "pix",
                SituacaoPagamento = "prometido",
                PrevisaoPagamento = "amanhã"
            }));
        }
    }

    private static async Task<WebApplication> CriarServidorAsync(
        string cenario, PreviaHttpAssistenteServico store, IaFalsa fake)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = cenario == "producao" ? "Production" : "Development"
            });

        builder.WebHost.UseTestServer();
        builder.Services.AddControllersWithViews(o =>
            o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()))
            .AddApplicationPart(typeof(AssistenteController).Assembly);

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
        builder.Services.AddDbContext<SimonAguasContexto>(o =>
            o.UseInMemoryDatabase(nomeBanco));
        builder.Services.AddIdentity<IdentityUser, IdentityRole>()
            .AddEntityFrameworkStores<SimonAguasContexto>();
        builder.Services.ConfigureApplicationCookie(o =>
        {
            o.Events.OnRedirectToLogin = contexto =>
            {
                contexto.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            o.Events.OnRedirectToAccessDenied = contexto =>
            {
                contexto.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        builder.Services.AddAuthorization();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton(store);
        builder.Services.AddSingleton<IServicoInteligenciaArtificial>(fake);
        builder.Services.AddScoped<ValidadorPedidoServico>();
        builder.Services.AddScoped<InterpretacaoPedidoServico>();

        var app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        // Identidade simulada somente no host de testes.
        app.Use(async (ctx, proximo) =>
        {
            if (cenario != "nao_autenticado")
            {
                var usuario = cenario == "outro_usuario" ? "outro-funcionario" : Dono;
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, usuario),
                        new Claim(ClaimTypes.Name, usuario)
                    }, "Teste"));
            }
            await proximo();
        });
        app.UseAuthorization();
        app.MapGet("/teste/csrf", (HttpContext ctx, IAntiforgery antiforgery) =>
            Results.Text(antiforgery.GetAndStoreTokens(ctx).RequestToken!));
        app.MapControllers();
        await app.StartAsync();
        return app;
    }

    private static async Task<HttpResponseMessage> EnviarAsync(
        HttpClient cliente, string cenario, string rota,
        Dictionary<string, object> corpo)
    {
        using var respostaCsrf = await cliente.GetAsync("/teste/csrf");
        respostaCsrf.EnsureSuccessStatusCode();
        var token = await respostaCsrf.Content.ReadAsStringAsync();
        var cookie = respostaCsrf.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, rota);
        requisicao.Headers.TryAddWithoutValidation("Cookie", cookie);

        if (cenario != "csrf_ausente")
            requisicao.Headers.Add("X-CSRF-TOKEN",
                cenario == "csrf_invalido" ? "token-invalido" : token);

        requisicao.Content = new StringContent(
            JsonSerializer.Serialize(corpo), Encoding.UTF8, "application/json");

        return await cliente.SendAsync(requisicao);
    }

    [Theory]
    [InlineData("textoProtegido")]
    [InlineData("mensagemComercial")]
    [InlineData("autorizado")]
    [InlineData("clienteId")]
    [InlineData("dadosProtegidos")]
    public async Task PreparacaoRejeitaCamposExtrasNoJsonReal(string campo)
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var fake = new IaFalsa();
        await using var app = await CriarServidorAsync("valido", store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");

        var corpo = new Dictionary<string, object> { ["texto"] = Texto, [campo] = true };
        using var resposta = await EnviarAsync(cliente, "valido", Rota, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        Assert.Equal(0, fake.Chamadas);

        // Os campos extras não podem consumir vagas de prévia.
        for (var i = 0; i < 4; i++)
        {
            using var valida = await EnviarAsync(cliente, "valido", Rota,
                new() { ["texto"] = Texto });
            Assert.Equal(HttpStatusCode.OK, valida.StatusCode);
        }
    }

    [Theory]
    [InlineData("texto")]
    [InlineData("mensagemComercial")]
    [InlineData("pedido")]
    [InlineData("idSincronizacao")]
    [InlineData("clienteId")]
    [InlineData("quantidade")]
    public async Task AutorizacaoRejeitaCamposExtrasSemConsumirPrevia(string campo)
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var fake = new IaFalsa();
        await using var app = await CriarServidorAsync("valido", store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");

        using var abertura = await EnviarAsync(cliente, "valido", Rota,
            new() { ["texto"] = Texto });
        Assert.Equal(HttpStatusCode.OK, abertura.StatusCode);
        using var json = JsonDocument.Parse(await abertura.Content.ReadAsStringAsync());
        var id = json.RootElement.GetProperty("previaId").GetGuid();
        var interpretar = $"{Rota}/{id}/interpretar";

        using var rejeitada = await EnviarAsync(cliente, "valido", interpretar,
            new() { ["autorizado"] = true, [campo] = "injetado" });
        Assert.Equal(HttpStatusCode.BadRequest, rejeitada.StatusCode);
        Assert.Equal(0, fake.Chamadas);

        using var aceita = await EnviarAsync(cliente, "valido", interpretar,
            new() { ["autorizado"] = true });
        Assert.Equal(HttpStatusCode.OK, aceita.StatusCode);
        Assert.Equal(1, fake.Chamadas);

        using var repetida = await EnviarAsync(cliente, "valido", interpretar,
            new() { ["autorizado"] = true });
        Assert.Equal(HttpStatusCode.NotFound, repetida.StatusCode);
        Assert.Equal(1, fake.Chamadas);
    }

    [Theory]
    [InlineData("csrf_ausente", 400)]
    [InlineData("csrf_invalido", 400)]
    [InlineData("nao_autenticado", 401)]
    public async Task PreparacaoAindaExigeAutenticacaoECsrf(string cenario, int status)
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var fake = new IaFalsa();
        await using var app = await CriarServidorAsync(cenario, store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        using var resposta = await EnviarAsync(cliente, cenario, Rota,
            new() { ["texto"] = Texto });
        Assert.Equal((HttpStatusCode)status, resposta.StatusCode);
        Assert.Equal(0, fake.Chamadas);
    }
}
