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

public sealed class QuitacaoHttpCsrfTestes
{
    private const string Dono = "funcionario-teste";
    private const string Rota = "/api/assistente/quitacoes";

    private sealed class ServicoFalso : IQuitacaoAssistenteServico
    {
        public bool SessaoValida { get; init; } = true;
        public int Preparacoes { get; private set; }
        public int Registros { get; private set; }
        public DadosQuitacaoHttpAssistente Dados { get; } = new(
            2, "João Teste", 10, Guid.NewGuid(), 22, 18m, FormaPagamento.Pix);

        public Task<bool> SessaoValidaAsync(string usuarioId, CancellationToken token) =>
            Task.FromResult(SessaoValida);

        public Task<ResultadoBuscaClienteDto> BuscarClienteAsync(
            string? nome, string? telefone, CancellationToken token) =>
            throw new InvalidOperationException("Consulta não esperada.");

        public Task<ResultadoContasQuitacaoAssistente> ConsultarContasAsync(
            ConsultarContasQuitacaoHttpDto dto, CancellationToken token) =>
            throw new InvalidOperationException("Consulta não esperada.");

        public Task<ResultadoPreparacaoQuitacaoAssistente> PrepararAsync(
            PrepararQuitacaoHttpDto dto, CancellationToken token)
        {
            Preparacoes++;
            return Task.FromResult(new ResultadoPreparacaoQuitacaoAssistente(Dados, null));
        }

        public Task<ResultadoRegistroQuitacaoAssistente> RegistrarAsync(
            RevisaoQuitacaoHttpAssistente revisao, CancellationToken token)
        {
            Registros++;
            return Task.FromResult(new ResultadoRegistroQuitacaoAssistente(
                new PagamentoQuitacaoAssistenteDto(8, revisao.Id,
                    revisao.Dados.VendaId, revisao.Dados.SaldoPendente,
                    revisao.Dados.FormaPagamento.ToString(), DateTime.UtcNow, "lucas"),
                null, false));
        }

        public Task<PagamentoQuitacaoAssistenteDto?> RecuperarAsync(
            string usuarioId, Guid id, CancellationToken token) =>
            Task.FromResult<PagamentoQuitacaoAssistenteDto?>(null);
    }

    private static async Task<WebApplication> CriarServidorAsync(
        string cenario, QuitacoesHttpAssistenteServico store, ServicoFalso fake)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = cenario == "producao" ? "Production" : "Development"
            });

        builder.WebHost.UseTestServer();
        builder.Services.AddControllersWithViews(o =>
            o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()))
            .AddApplicationPart(typeof(AssistenteQuitacoesController).Assembly);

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
        builder.Services.AddSingleton<IQuitacaoAssistenteServico>(fake);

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
    [InlineData("cliente_errado", 404)]
    [InlineData("retirada", 404)]
    [InlineData("legado", 404)]
    [InlineData("sessao_invalida", 403)]
    [InlineData("producao", 404)]
    [InlineData("valido", 200)]
    public async Task EntregaAssistenteExigeConfirmacaoERepeticaoNaoAlteraRegistro(
        string cenario, int statusEsperado)
    {
        using var store = new QuitacoesHttpAssistenteServico(TimeProvider.System);
        var fake = new ServicoFalso { SessaoValida = cenario != "sessao_invalida" };
        await using var app = await CriarServidorAsync(cenario, store, fake);
        await using (var escopo = app.Services.CreateAsyncScope())
        {
            var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
            banco.Clientes.Add(new Cliente { Id = 2, Nome = "João Teste", IdSincronizacao = Guid.NewGuid() });
            banco.Vendas.Add(new Venda { Id = 32, ClienteId = 2, IdSincronizacao = Guid.NewGuid(),
                Entrega = cenario != "retirada", EntregaAcompanhada = cenario != "legado", ValorTotal = 12m });
            await banco.SaveChangesAsync();
        }
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        var corpo = new Dictionary<string, object>
        {
            ["clienteId"] = cenario == "cliente_errado" ? 99 : 2,
            ["confirmado"] = cenario != "sem_confirmacao"
        };
        if (cenario == "campo_injetado") corpo["valorRecebido"] = 12m;
        const string rota = "/api/assistente/entregas/32/confirmar";
        using var resposta = await EnviarAsync(cliente, cenario, rota, corpo);
        Assert.Equal((HttpStatusCode)statusEsperado, resposta.StatusCode);
        await using var leitura = app.Services.CreateAsyncScope();
        var bd = leitura.ServiceProvider.GetRequiredService<SimonAguasContexto>();
        var venda = await bd.Vendas.AsNoTracking().SingleAsync();
        if (cenario == "valido")
        {
            Assert.NotNull(venda.DataEntrega);
            Assert.Equal(Dono, venda.EntreguePor);
            using var repetida = await EnviarAsync(cliente, cenario, rota, corpo);
            Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
            var depois = await bd.Vendas.AsNoTracking().SingleAsync();
            Assert.Equal(venda.DataEntrega, depois.DataEntrega);
            Assert.Equal(venda.EntreguePor, depois.EntreguePor);
        }
        else Assert.Null(venda.DataEntrega);
        Assert.Equal(12m, venda.ValorTotal);
        Assert.Empty(await bd.Pagamentos.ToListAsync());
        Assert.Empty(await bd.ContasReceber.ToListAsync());
        Assert.Empty(await bd.MovimentacoesEstoque.ToListAsync());
        Assert.Equal(0, fake.Registros);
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
        using var store = new QuitacoesHttpAssistenteServico(TimeProvider.System);
        var fake = new ServicoFalso { SessaoValida = cenario != "sessao_invalida" };
        var revisao = store.Criar(Dono, fake.Dados)!;

        await using var app = await CriarServidorAsync(cenario, store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");

        var corpo = new Dictionary<string, object>
        {
            ["quitacaoId"] = revisao.Id,
            ["versao"] = cenario == "versao_incorreta" ? revisao.Versao + 1 : revisao.Versao,
            ["confirmado"] = cenario != "sem_confirmacao"
        };

        if (cenario == "campo_injetado")
            corpo["valorRecebido"] = 0.01m;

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
        Assert.Equal(0, await banco.Pagamentos.CountAsync());
        Assert.Equal(0, await banco.Vendas.CountAsync());
    }

    [Theory]
    [InlineData("nao_autenticado", 401)]
    [InlineData("csrf_ausente", 400)]
    [InlineData("csrf_invalido", 400)]
    [InlineData("sem_recebimento", 400)]
    [InlineData("sem_cliente_confirmado", 400)]
    [InlineData("campo_injetado", 400)]
    [InlineData("valido", 200)]
    public async Task RevisaoNaoGravaEExigeDeclaracaoDoOperador(
        string cenario, int statusEsperado)
    {
        using var store = new QuitacoesHttpAssistenteServico(TimeProvider.System);
        var fake = new ServicoFalso();
        await using var app = await CriarServidorAsync(cenario, store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");

        var corpo = new Dictionary<string, object>
        {
            ["nome"] = "João Teste",
            ["clienteId"] = 2,
            ["clienteConfirmado"] = cenario != "sem_cliente_confirmado",
            ["contaId"] = 10,
            ["valorRecebido"] = 18m,
            ["formaPagamento"] = 2,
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
            var id = json.RootElement.GetProperty("quitacaoId").GetGuid();
            Assert.True(json.RootElement.GetProperty("somenteRevisao").GetBoolean());
            Assert.NotNull(store.Obter(Dono, id));
        }
    }
}
