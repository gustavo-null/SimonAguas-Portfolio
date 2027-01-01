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

public sealed class DevolucaoHttpCsrfTestes
{
    private const string Dono = "funcionario-teste";
    private const string Rota = "/api/assistente/devolucoes";

    private sealed class ServicoFalso : IDevolucaoAssistenteServico
    {
        public bool SessaoValida { get; init; } = true;
        public int Preparacoes { get; private set; }
        public int Registros { get; private set; }
        public DadosDevolucaoHttpAssistente Dados { get; } = new(
            2, "João Teste", 4, Guid.NewGuid(), 1, "Demoágua", 2, 1);

        public Task<bool> SessaoValidaAsync(string usuarioId, CancellationToken token) =>
            Task.FromResult(SessaoValida);

        public Task<ResultadoBuscaClienteDto> BuscarClienteAsync(
            string? nome, string? telefone, CancellationToken token) =>
            throw new InvalidOperationException("Consulta não esperada.");

        public Task<ResultadoEmprestimosDevolucaoAssistente> ConsultarEmprestimosAsync(
            ConsultarEmprestimosDevolucaoHttpDto dto, CancellationToken token) =>
            throw new InvalidOperationException("Consulta não esperada.");

        public Task<ResultadoPreparacaoDevolucaoAssistente> PrepararAsync(
            PrepararDevolucaoHttpDto dto, CancellationToken token)
        {
            Preparacoes++;
            return Task.FromResult(new ResultadoPreparacaoDevolucaoAssistente(Dados, null));
        }

        public Task<ResultadoRegistroDevolucaoAssistente> RegistrarAsync(
            RevisaoDevolucaoHttpAssistente revisao, CancellationToken token)
        {
            Registros++;
            return Task.FromResult(new ResultadoRegistroDevolucaoAssistente(
                new RegistroDevolucaoAssistenteDto(8, revisao.Id,
                    revisao.Dados.EmprestimoId, revisao.Dados.ClienteId,
                    revisao.Dados.ProdutoId, revisao.Dados.Quantidade, DateTime.UtcNow, "lucas"),
                null, false));
        }

        public Task<RegistroDevolucaoAssistenteDto?> RecuperarAsync(
            string usuarioId, Guid id, CancellationToken token) =>
            Task.FromResult<RegistroDevolucaoAssistenteDto?>(null);
    }

    private static async Task<WebApplication> CriarServidorAsync(
        string cenario, DevolucoesHttpAssistenteServico store, ServicoFalso fake)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = cenario == "producao" ? "Production" : "Development"
            });

        builder.WebHost.UseTestServer();
        builder.Services.AddControllersWithViews(o =>
            o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()))
            .AddApplicationPart(typeof(AssistenteDevolucoesController).Assembly);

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
        builder.Services.AddSingleton<IDevolucaoAssistenteServico>(fake);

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
    [InlineData("nao_autenticado", 401)]
    [InlineData("csrf_ausente", 400)]
    [InlineData("csrf_invalido", 400)]
    [InlineData("sem_confirmacao", 400)]
    [InlineData("campo_injetado", 400)]
    [InlineData("outro_usuario", 404)]
    [InlineData("versao_incorreta", 409)]
    [InlineData("sessao_invalida", 403)]
    [InlineData("producao", 404)]
    [InlineData("valido", 200)]
    public async Task RegistroExigeAutenticacaoCsrfERevisaoValida(
        string cenario, int statusEsperado)
    {
        using var store = new DevolucoesHttpAssistenteServico(TimeProvider.System);
        var fake = new ServicoFalso { SessaoValida = cenario != "sessao_invalida" };
        var revisao = store.Criar(Dono, fake.Dados)!;

        await using var app = await CriarServidorAsync(cenario, store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");

        var corpo = new Dictionary<string, object>
        {
            ["devolucaoId"] = revisao.Id,
            ["versao"] = cenario == "versao_incorreta" ? revisao.Versao + 1 : revisao.Versao,
            ["confirmado"] = cenario != "sem_confirmacao"
        };

        if (cenario == "campo_injetado")
            corpo["quantidade"] = 2;

        using var resposta = await EnviarAsync(cliente, cenario, Rota + "/registrar", corpo);
        Assert.Equal((HttpStatusCode)statusEsperado, resposta.StatusCode);

        if (cenario == "valido")
        {
            using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
            Assert.Equal(revisao.Id, json.RootElement.GetProperty("idSincronizacao").GetGuid());
            Assert.Equal("registrada", json.RootElement.GetProperty("situacao").GetString());
            Assert.Null(store.Obter(Dono, revisao.Id));
            Assert.Equal(1, fake.Registros);

            using var repetida = await EnviarAsync(cliente, cenario, Rota + "/registrar", corpo);
            Assert.Equal(HttpStatusCode.NotFound, repetida.StatusCode);
            Assert.Equal(1, fake.Registros);
        }
        else
        {
            Assert.Equal(0, fake.Registros);
            Assert.Equal(revisao, store.Obter(Dono, revisao.Id));
        }

        // O host usa o serviço simulado: estas requisições não alteram
        // as tabelas comerciais, inclusive no cenário HTTP válido.
        await using var escopo = app.Services.CreateAsyncScope();
        var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
        Assert.Equal(0, await banco.DevolucoesGarrafao.CountAsync());
        Assert.Equal(0, await banco.EmprestimosGarrafao.CountAsync());
        Assert.Equal(0, await banco.Vendas.CountAsync());
    }

    [Theory]
    [InlineData("nao_autenticado", 401)]
    [InlineData("csrf_ausente", 400)]
    [InlineData("csrf_invalido", 400)]
    [InlineData("sem_recebimento", 400)]
    [InlineData("sem_marca", 400)]
    [InlineData("quantidade_excessiva", 400)]
    [InlineData("sem_cliente_confirmado", 400)]
    [InlineData("campo_injetado", 400)]
    [InlineData("valido", 200)]
    public async Task RevisaoNaoGravaEExigeDeclaracaoDoOperador(
        string cenario, int statusEsperado)
    {
        using var store = new DevolucoesHttpAssistenteServico(TimeProvider.System);
        var fake = new ServicoFalso();
        await using var app = await CriarServidorAsync(cenario, store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");

        var corpo = new Dictionary<string, object>
        {
            ["nome"] = "João Teste",
            ["clienteId"] = 2,
            ["clienteConfirmado"] = cenario != "sem_cliente_confirmado",
            ["emprestimoId"] = 4,
            ["produtoId"] = cenario == "sem_marca" ? 0 : 1,
            ["saldoConferido"] = 2,
            ["quantidade"] = cenario == "quantidade_excessiva" ? 3 : 1,
            ["recebido"] = cenario != "sem_recebimento"
        };

        if (cenario == "campo_injetado")
            corpo["idSincronizacao"] = Guid.NewGuid();

        using var resposta = await EnviarAsync(cliente, cenario, Rota + "/revisar", corpo);
        Assert.Equal((HttpStatusCode)statusEsperado, resposta.StatusCode);
        Assert.Equal(cenario == "valido" ? 1 : 0, fake.Preparacoes);
        Assert.Equal(0, fake.Registros);

        if (cenario == "valido")
        {
            using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
            var id = json.RootElement.GetProperty("devolucaoId").GetGuid();
            Assert.True(json.RootElement.GetProperty("somenteRevisao").GetBoolean());
            Assert.NotNull(store.Obter(Dono, id));
        }
    }
}
