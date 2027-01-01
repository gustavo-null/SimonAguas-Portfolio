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
using SimonAguas.API.Servicos;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class ConversaContextualHttpTestes
{
    private const string Dono = "funcionario-teste";
    private const string Rota = "/api/assistente/contexto/previas";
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
        public string? Mensagem { get; private set; }
        public string Resposta { get; set; } = """{"tipo":"conversa","resposta":"Posso explicar como funciona o sistema.","pedido":null}""";

        public Task<string> GerarRespostaAsync(string instrucao, string mensagem,
            CancellationToken cancellationToken = default, bool retornarJson = false)
        {
            Chamadas++;
            Assert.True(retornarJson);
            Mensagem = mensagem;
            return Task.FromResult(Resposta);
        }
    }

    private static async Task<WebApplication> CriarServidorAsync(
        string cenario, PreviaHttpAssistenteServico store, IaFalsa fake)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = cenario.StartsWith("producao", StringComparison.Ordinal) ? "Production" : "Development"
            });

        builder.Services.Configure<ConfiguracaoAcessoAssistente>(o =>
            o.HabilitadoEmProducao = cenario.StartsWith("producao_habilitada", StringComparison.Ordinal));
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
        builder.Services.AddScoped<ResponsavelInterceptor>();
        builder.Services.AddDbContext<SimonAguasContexto>((sp, o) =>
            o.UseInMemoryDatabase(nomeBanco)
                .AddInterceptors(sp.GetRequiredService<ResponsavelInterceptor>()));
        builder.Services.AddScoped<DespesaServico>();
        builder.Services.AddScoped<EstoqueServico>();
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
            if (cenario != "nao_autenticado" && cenario != "producao_habilitada_nao_autenticado")
            {
                var usuario = cenario == "outro_usuario" || ctx.Request.Headers.ContainsKey("X-Teste-Outro-Usuario") ? "outro-funcionario" : Dono;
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
        Dictionary<string, object> corpo, HttpMethod? metodo = null, bool outroUsuario = false)
    {
        using var reqCsrf = new HttpRequestMessage(HttpMethod.Get, "/teste/csrf");
        if (outroUsuario) reqCsrf.Headers.Add("X-Teste-Outro-Usuario", "1");
        using var respostaCsrf = await cliente.SendAsync(reqCsrf);
        respostaCsrf.EnsureSuccessStatusCode();
        var token = await respostaCsrf.Content.ReadAsStringAsync();
        var cookie = respostaCsrf.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        using var requisicao = new HttpRequestMessage(metodo ?? HttpMethod.Post, rota);
        if (outroUsuario) requisicao.Headers.Add("X-Teste-Outro-Usuario", "1");
        requisicao.Headers.TryAddWithoutValidation("Cookie", cookie);

        if (cenario != "csrf_ausente")
            requisicao.Headers.Add("X-CSRF-TOKEN",
                cenario == "csrf_invalido" ? "token-invalido" : token);

        if (metodo != HttpMethod.Get) requisicao.Content = new StringContent(
            JsonSerializer.Serialize(corpo), Encoding.UTF8, "application/json");

        return await cliente.SendAsync(requisicao);
    }

    [Fact]
    public async Task AdministracaoOcrExigeAutorizacaoERetornaSomenteSugestoes()
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var fake = new IaFalsa { Resposta = """
            {"tipo":"administracao","administracao":[{"acao":"cadastrar_cliente","cliente":"[CLIENTE_01]"},{"acao":"reajustar_preco","escopo":"todos","modalidade":"troca","modo":"somar","valor":1}]}
            """ };
        await using var app = await CriarServidorAsync("valido", store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        using var abertura = await EnviarAsync(cliente, "valido", Rota, new()
        {
            ["texto"] = "Cadastre cliente chamada Lara Fictícia; aumente todas as trocas em um real.",
            ["imagem"] = true
        });
        Assert.Equal(HttpStatusCode.OK, abertura.StatusCode);
        using var previa = JsonDocument.Parse(await abertura.Content.ReadAsStringAsync());
        Assert.DoesNotContain("Lara Fictícia", previa.RootElement.GetProperty("textoParaEnviar").GetString());
        var rota = $"{Rota}/{previa.RootElement.GetProperty("previaId").GetGuid()}/interpretar";
        using var negada = await EnviarAsync(cliente, "valido", rota, new() { ["autorizado"] = false });
        Assert.Equal(HttpStatusCode.BadRequest, negada.StatusCode);
        Assert.Equal(0, fake.Chamadas);
        using var aceita = await EnviarAsync(cliente, "valido", rota, new() { ["autorizado"] = true });
        Assert.Equal(HttpStatusCode.OK, aceita.StatusCode);
        using var json = JsonDocument.Parse(await aceita.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("somenteRevisao").GetBoolean());
        Assert.Equal(2, json.RootElement.GetProperty("administracao").GetArrayLength());
        Assert.Equal("Lara Fictícia", json.RootElement.GetProperty("administracao")[0].GetProperty("cliente").GetString());
        Assert.DoesNotContain("Lara Fictícia", fake.Mensagem!);
        Assert.Equal(1, fake.Chamadas);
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
        var textoParaEnviar = json.RootElement.GetProperty("textoParaEnviar").GetString();
        Assert.DoesNotContain("Luiza Fictícia", textoParaEnviar);
        var interpretar = $"{Rota}/{id}/interpretar";

        using var rejeitada = await EnviarAsync(cliente, "valido", interpretar,
            new() { ["autorizado"] = true, [campo] = "injetado" });
        Assert.Equal(HttpStatusCode.BadRequest, rejeitada.StatusCode);
        Assert.Equal(0, fake.Chamadas);

        using var aceita = await EnviarAsync(cliente, "valido", interpretar,
            new() { ["autorizado"] = true });
        Assert.Equal(HttpStatusCode.OK, aceita.StatusCode);
        Assert.Equal(1, fake.Chamadas);
        Assert.Equal(textoParaEnviar, fake.Mensagem);
        using var retorno = JsonDocument.Parse(await aceita.Content.ReadAsStringAsync());
        Assert.Equal("conversa", retorno.RootElement.GetProperty("tipo").GetString());
        Assert.False(retorno.RootElement.TryGetProperty("interpretacaoId", out _));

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

    [Theory]
    [InlineData("producao", "valido", 404)]
    [InlineData("producao_habilitada", "valido", 200)]
    [InlineData("producao_habilitada", "csrf_ausente", 400)]
    [InlineData("producao_habilitada", "csrf_invalido", 400)]
    [InlineData("producao_habilitada_nao_autenticado", "valido", 401)]
    public async Task ProducaoControlaAcessoSemConsumirGemini(string ambiente, string envio, int esperado)
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var fake = new IaFalsa();
        await using var app = await CriarServidorAsync(ambiente, store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        using var resposta = await EnviarAsync(cliente, envio, Rota, new() { ["texto"] = Texto });
        Assert.Equal((HttpStatusCode)esperado, resposta.StatusCode);
        Assert.Equal(0, fake.Chamadas);
    }

    [Fact]
    public async Task OiRespondeLocalmenteSemGeminiOuPrevia()
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var fake = new IaFalsa();
        await using var app = await CriarServidorAsync("valido", store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        using var resposta = await EnviarAsync(cliente, "valido", Rota, new() { ["texto"] = "Oi!" });
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("local").GetBoolean());
        Assert.False(json.RootElement.TryGetProperty("previaId", out _));
        Assert.Equal(0, fake.Chamadas);
    }

    [Fact]
    public async Task PedidoSoAbreRevisaoDepoisDeConsentimento()
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var fake = new IaFalsa
        {
            Resposta = """{"tipo":"pedido","pedido":{"intencao":"registrar_venda","itens":[{"produto":"Demoágua","quantidade":2,"tipoVenda":"troca"}],"modalidadeRecebimento":"retirada"}}"""
        };
        await using var app = await CriarServidorAsync("valido", store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        using var abertura = await EnviarAsync(cliente, "valido", Rota,
            new() { ["texto"] = "Cliente fictício\nQuero 2 Demoágua de troca.\n15:26\nQuero retirada.", ["imagem"] = true });
        Assert.Equal(HttpStatusCode.OK, abertura.StatusCode);
        using var json = JsonDocument.Parse(await abertura.Content.ReadAsStringAsync());
        var id = json.RootElement.GetProperty("previaId").GetGuid();
        var interpretar = $"{Rota}/{id}/interpretar";
        using var negada = await EnviarAsync(cliente, "valido", interpretar, new() { ["autorizado"] = false });
        Assert.Equal(HttpStatusCode.BadRequest, negada.StatusCode);
        Assert.Equal(0, fake.Chamadas);
        using var aceita = await EnviarAsync(cliente, "valido", interpretar, new() { ["autorizado"] = true });
        Assert.Equal(HttpStatusCode.OK, aceita.StatusCode);
        using var retorno = JsonDocument.Parse(await aceita.Content.ReadAsStringAsync());
        Assert.Equal("pedido", retorno.RootElement.GetProperty("tipo").GetString());
        Assert.True(retorno.RootElement.GetProperty("somenteRevisao").GetBoolean());
        Assert.True(retorno.RootElement.GetProperty("interpretacaoId").GetGuid() != Guid.Empty);
        Assert.False(retorno.RootElement.TryGetProperty("vendaId", out _));
        Assert.Equal(1, fake.Chamadas);
    }

    [Fact]
    public async Task FormularioPermiteCompletarPedidoSemOutraChamadaGemini()
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var fake = new IaFalsa();
        var original = store.Rascunhos.GuardarInterpretacao(Dono,
            new InterpretacaoPedidoDto { Intencao = "registrar_venda", ModalidadeRecebimento = "entrega",
                Itens = [new ItemPedidoDto { Quantidade = 12 }] }, null, null)!;
        await using var app = await CriarServidorAsync("valido", store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        var rota = $"/api/assistente/contexto/pedidos/{original.Id}/revisar";
        var corpo = new Dictionary<string, object>
        {
            ["cliente"] = "João Teste", ["modalidadeRecebimento"] = "entrega",
            ["formaPagamento"] = "pix", ["situacaoPagamento"] = "prometido",
            ["previsaoPagamento"] = "amanhã",
            ["itens"] = new[] { new { produto = "Demoágua", quantidade = 12, tipoVenda = "troca" } }
        };
        using var semCsrf = await EnviarAsync(cliente, "csrf_ausente", rota, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, semCsrf.StatusCode);
        Assert.NotNull(store.Rascunhos.Obter(Dono, original.Id));
        corpo["confirmado"] = true;
        using var campoExtra = await EnviarAsync(cliente, "valido", rota, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, campoExtra.StatusCode);
        corpo.Remove("confirmado");
        using var outro = await EnviarAsync(cliente, "valido",
            $"/api/assistente/contexto/pedidos/{Guid.NewGuid()}/revisar", corpo);
        Assert.Equal(HttpStatusCode.NotFound, outro.StatusCode);
        using var resposta = await EnviarAsync(cliente, "valido", rota, corpo);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
        var novoId = json.RootElement.GetProperty("interpretacaoId").GetGuid();
        Assert.NotEqual(original.Id, novoId);
        Assert.True(json.RootElement.GetProperty("somenteRevisao").GetBoolean());
        Assert.False(json.RootElement.TryGetProperty("vendaId", out _));
        Assert.Null(store.Rascunhos.Obter(Dono, original.Id));
        var nova = store.Rascunhos.Obter(Dono, novoId)!;
        Assert.Equal(0L, nova.Versao);
        Assert.Equal("João Teste", nova.Pedido.Cliente);
        Assert.Equal(12, nova.Pedido.Itens.Single().Quantidade);
        Assert.Equal("prometido", nova.Pedido.SituacaoPagamento);
        Assert.Equal(0, fake.Chamadas);
        using var repetida = await EnviarAsync(cliente, "valido", rota, corpo);
        Assert.Equal(HttpStatusCode.NotFound, repetida.StatusCode);
    }

    [Fact]
    public async Task ErroJsonTemDiagnosticoSemVazarConteudo()
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var fake = new IaFalsa { Resposta = "texto inválido sigiloso" };
        await using var app = await CriarServidorAsync("valido", store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        using var abertura = await EnviarAsync(cliente,"valido",Rota,new() { ["texto"] = Texto });
        using var json = JsonDocument.Parse(await abertura.Content.ReadAsStringAsync());
        var id = json.RootElement.GetProperty("previaId").GetGuid();
        using var resposta = await EnviarAsync(cliente,"valido",$"{Rota}/{id}/interpretar",
            new() { ["autorizado"] = true });
        Assert.Equal(HttpStatusCode.ServiceUnavailable,resposta.StatusCode);
        var conteudo = await resposta.Content.ReadAsStringAsync();
        Assert.Contains("resposta_json",conteudo);
        Assert.DoesNotContain("sigiloso",conteudo);
        Assert.Equal(1,fake.Chamadas);
    }

    [Theory]
    [InlineData("valido")]
    [InlineData("producao_habilitada")]
    public async Task DespesaContextualExigeConfirmacaoEPermiteRecuperacaoPorResponsavel(string ambiente)
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var fake = new IaFalsa
        {
            Resposta = """{"tipo":"despesa","resposta":"Confira","pedido":null,"vaziosDeclarados":null,"despesa":{"categoria":"Combustível","descricao":"Gasolina","valor":50.25,"data":"ontem"}}"""
        };
        await using var app = await CriarServidorAsync(ambiente, store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        await using var scope = app.Services.CreateAsyncScope();
        var banco = scope.ServiceProvider.GetRequiredService<SimonAguasContexto>();
        banco.CategoriasDespesa.AddRange(
            new CategoriaDespesa { Id = 1, Nome = "Combustível", IdSincronizacao = Guid.NewGuid() },
            new CategoriaDespesa { Id = 2, Nome = "Compra de água", IdSincronizacao = Guid.NewGuid() },
            new CategoriaDespesa { Id = 3, Nome = "Inativa", Ativo = false, IdSincronizacao = Guid.NewGuid() });
        await banco.SaveChangesAsync();

        using var abertura = await EnviarAsync(cliente, "valido", Rota, new() { ["texto"] = "Gastei 50,25 de gasolina ontem." });
        abertura.EnsureSuccessStatusCode();
        using var previa = JsonDocument.Parse(await abertura.Content.ReadAsStringAsync());
        var previaId = previa.RootElement.GetProperty("previaId").GetGuid();
        using var interpretada = await EnviarAsync(cliente, "valido", $"{Rota}/{previaId}/interpretar", new() { ["autorizado"] = true });
        interpretada.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await interpretada.Content.ReadAsStringAsync());
        Assert.Equal("despesa", json.RootElement.GetProperty("tipo").GetString());
        Assert.True(json.RootElement.GetProperty("somenteRevisao").GetBoolean());
        Assert.Equal(50.25m, json.RootElement.GetProperty("despesa").GetProperty("valor").GetDecimal());
        Assert.Equal(1, fake.Chamadas);
        Assert.False(await banco.Despesas.AnyAsync());

        const string registro = "/api/assistente/despesas/registrar";
        var id = Guid.NewGuid();
        var corpo = new Dictionary<string, object>
        {
            ["idSincronizacao"] = id, ["confirmado"] = false, ["categoriaDespesaId"] = 1,
            ["descricao"] = "Gasolina", ["valor"] = 50.25m, ["data"] = "2025-01-02"
        };
        using var semConfirmacao = await EnviarAsync(cliente, "valido", registro, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, semConfirmacao.StatusCode);
        corpo["confirmado"] = true;
        using var semCsrf = await EnviarAsync(cliente, "csrf_ausente", registro, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, semCsrf.StatusCode);
        corpo["categoriaDespesaId"] = 2;
        using var compra = await EnviarAsync(cliente, "valido", registro, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, compra.StatusCode);
        corpo["categoriaDespesaId"] = 3;
        using var inativa = await EnviarAsync(cliente, "valido", registro, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, inativa.StatusCode);
        corpo["categoriaDespesaId"] = 1;
        corpo["valor"] = 50.251m;
        using var invalida = await EnviarAsync(cliente, "valido", registro, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        corpo["valor"] = 50.25m;
        corpo["data"] = "9999-12-31";
        using var futura = await EnviarAsync(cliente, "valido", registro, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, futura.StatusCode);
        corpo["data"] = "2025-01-02";
        corpo["responsavelId"] = "outro";
        using var adulterada = await EnviarAsync(cliente, "valido", registro, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, adulterada.StatusCode);
        corpo.Remove("responsavelId");
        Assert.False(await banco.Despesas.AnyAsync());

        using var criada = await EnviarAsync(cliente, "valido", registro, corpo);
        criada.EnsureSuccessStatusCode();
        using var repetida = await EnviarAsync(cliente, "valido", registro, corpo);
        repetida.EnsureSuccessStatusCode();
        using var comprovante = JsonDocument.Parse(await repetida.Content.ReadAsStringAsync());
        Assert.Equal("ja_registrada", comprovante.RootElement.GetProperty("situacao").GetString());
        Assert.Equal(id, comprovante.RootElement.GetProperty("idSincronizacao").GetGuid());
        var salva = await banco.Despesas.AsNoTracking().SingleAsync();
        Assert.Equal(Dono, salva.ResponsavelId);
        Assert.Equal(50.25m, salva.Valor);
        Assert.Equal(new DateTime(2025, 1, 2, 15, 0, 0, DateTimeKind.Utc), salva.DataDespesa);

        using var outro = await EnviarAsync(cliente, "valido", registro, corpo, outroUsuario: true);
        Assert.Equal(HttpStatusCode.BadRequest, outro.StatusCode);
        corpo["valor"] = 51m;
        using var conflito = await EnviarAsync(cliente, "valido", registro, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, conflito.StatusCode);
        var rota = $"/api/assistente/despesas/confirmacoes/{id}";
        using var recuperada = await EnviarAsync(cliente, "valido", rota, new(), HttpMethod.Get);
        recuperada.EnsureSuccessStatusCode();
        using var negada = await EnviarAsync(cliente, "valido", rota, new(), HttpMethod.Get, outroUsuario: true);
        Assert.Equal(HttpStatusCode.NotFound, negada.StatusCode);
        Assert.Equal(1, await banco.Despesas.CountAsync());
        Assert.Equal(1, fake.Chamadas);
    }

    [Theory]
    [InlineData("nao_autenticado", HttpStatusCode.Unauthorized)]
    [InlineData("producao", HttpStatusCode.NotFound)]
    public async Task DespesasDoAssistenteRespeitamAmbienteESessao(string cenario, HttpStatusCode esperado)
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        await using var app = await CriarServidorAsync(cenario, store, new IaFalsa());
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        using var resposta = await EnviarAsync(cliente, "valido", "/api/assistente/despesas/registrar", new()
        {
            ["idSincronizacao"] = Guid.NewGuid(), ["confirmado"] = true,
            ["categoriaDespesaId"] = 1, ["valor"] = 10, ["data"] = "2025-01-02"
        });
        Assert.Equal(esperado, resposta.StatusCode);
    }
    [Theory]
    [InlineData("valido")]
    [InlineData("producao_habilitada")]
    public async Task CompraContextualGeraUmaEntradaEUmaDespesaComConfirmacao(string ambiente)
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var fake = new IaFalsa
        {
            Resposta = """{"tipo":"compra","pedido":null,"vaziosDeclarados":null,"compra":{"produto":"Demoágua","quantidade":20,"custoUnitario":3.50,"data":"ontem"}}"""
        };
        await using var app = await CriarServidorAsync(ambiente, store, fake);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        await using var scope = app.Services.CreateAsyncScope();
        var banco = scope.ServiceProvider.GetRequiredService<SimonAguasContexto>();
        banco.CategoriasDespesa.Add(new CategoriaDespesa { Id = 1, Nome = "Compra de água", IdSincronizacao = Guid.NewGuid() });
        banco.Produtos.AddRange(
            new Produto { Id = 1, Nome = "Demoágua", ControlaEstoque = true, PrecoTroca = 6, IdSincronizacao = Guid.NewGuid() },
            new Produto { Id = 2, Nome = "Sem estoque", ControlaEstoque = false, PrecoTroca = 6, IdSincronizacao = Guid.NewGuid() },
            new Produto { Id = 3, Nome = "Inativo", Ativo = false, ControlaEstoque = true, PrecoTroca = 6, IdSincronizacao = Guid.NewGuid() });
        await banco.SaveChangesAsync();
        using var abertura = await EnviarAsync(cliente, "valido", Rota, new() { ["texto"] = "Comprei 20 Demoágua por 3,50 cada ontem." });
        abertura.EnsureSuccessStatusCode();
        using var previa = JsonDocument.Parse(await abertura.Content.ReadAsStringAsync());
        using var interpretada = await EnviarAsync(cliente, "valido", $"{Rota}/{previa.RootElement.GetProperty("previaId").GetGuid()}/interpretar", new() { ["autorizado"] = true });
        interpretada.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await interpretada.Content.ReadAsStringAsync());
        Assert.Equal("compra", json.RootElement.GetProperty("tipo").GetString());
        Assert.True(json.RootElement.GetProperty("somenteRevisao").GetBoolean());
        Assert.Equal(3.50m, json.RootElement.GetProperty("compra").GetProperty("custoUnitario").GetDecimal());
        Assert.False(await banco.MovimentacoesEstoque.AnyAsync());
        Assert.False(await banco.Despesas.AnyAsync());

        const string rota = "/api/assistente/compras/registrar";
        var id = Guid.NewGuid();
        var corpo = new Dictionary<string, object>
        {
            ["idSincronizacao"] = id, ["confirmado"] = false, ["produtoId"] = 1,
            ["quantidade"] = 20, ["custoUnitario"] = 3.50m, ["data"] = "2025-01-02"
        };
        using var semConfirmacao = await EnviarAsync(cliente, "valido", rota, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, semConfirmacao.StatusCode);
        corpo["confirmado"] = true;
        using var semCsrf = await EnviarAsync(cliente, "csrf_ausente", rota, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, semCsrf.StatusCode);
        foreach (var produtoId in new[] { 2, 3, 99 })
        {
            corpo["produtoId"] = produtoId;
            using var rejeitada = await EnviarAsync(cliente, "valido", rota, corpo);
            Assert.Equal(HttpStatusCode.BadRequest, rejeitada.StatusCode);
        }
        corpo["produtoId"] = 1;
        corpo["quantidade"] = 0;
        using var quantidadeInvalida = await EnviarAsync(cliente, "valido", rota, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, quantidadeInvalida.StatusCode);
        corpo["quantidade"] = 20;
        corpo["custoUnitario"] = 3.501m;
        using var custoInvalido = await EnviarAsync(cliente, "valido", rota, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, custoInvalido.StatusCode);
        corpo["custoUnitario"] = 3.50m;
        corpo["data"] = "9999-12-31";
        using var futura = await EnviarAsync(cliente, "valido", rota, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, futura.StatusCode);
        corpo["data"] = "2025-01-02";
        corpo["responsavelId"] = "outro";
        using var adulterada = await EnviarAsync(cliente, "valido", rota, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, adulterada.StatusCode);
        corpo.Remove("responsavelId");
        Assert.False(await banco.Despesas.AnyAsync());
        using var criada = await EnviarAsync(cliente, "valido", rota, corpo);
        criada.EnsureSuccessStatusCode();
        using var repetida = await EnviarAsync(cliente, "valido", rota, corpo);
        repetida.EnsureSuccessStatusCode();
        using var recibo = JsonDocument.Parse(await repetida.Content.ReadAsStringAsync());
        Assert.Equal("ja_registrada", recibo.RootElement.GetProperty("situacao").GetString());
        var entrada = await banco.MovimentacoesEstoque.AsNoTracking().SingleAsync();
        var despesa = await banco.Despesas.AsNoTracking().SingleAsync();
        Assert.Equal(Dono, entrada.ResponsavelId);
        Assert.Equal(Dono, despesa.ResponsavelId);
        Assert.Equal(despesa.Id, entrada.DespesaId);
        Assert.Equal(70m, despesa.Valor);
        Assert.Equal(20, entrada.Quantidade);
        Assert.Equal(TipoMovimentacao.Entrada, entrada.Tipo);
        Assert.Equal(entrada.DataMovimentacao, despesa.DataDespesa);
        using var outro = await EnviarAsync(cliente, "valido", rota, corpo, outroUsuario: true);
        Assert.Equal(HttpStatusCode.BadRequest, outro.StatusCode);
        corpo["quantidade"] = 21;
        using var conflito = await EnviarAsync(cliente, "valido", rota, corpo);
        Assert.Equal(HttpStatusCode.BadRequest, conflito.StatusCode);
        var recuperar = $"/api/assistente/compras/confirmacoes/{id}";
        using var recuperada = await EnviarAsync(cliente, "valido", recuperar, new(), HttpMethod.Get);
        recuperada.EnsureSuccessStatusCode();
        using var negada = await EnviarAsync(cliente, "valido", recuperar, new(), HttpMethod.Get, outroUsuario: true);
        Assert.Equal(HttpStatusCode.NotFound, negada.StatusCode);
        Assert.Equal(1, await banco.MovimentacoesEstoque.CountAsync());
        Assert.Equal(1, await banco.Despesas.CountAsync());
        Assert.Equal(1, fake.Chamadas);
    }

    [Theory]
    [InlineData("nao_autenticado", HttpStatusCode.Unauthorized)]
    [InlineData("producao", HttpStatusCode.NotFound)]
    public async Task ComprasDoAssistenteRespeitamAmbienteESessao(string cenario, HttpStatusCode esperado)
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        await using var app = await CriarServidorAsync(cenario, store, new IaFalsa());
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");
        using var resposta = await EnviarAsync(cliente, "valido", "/api/assistente/compras/registrar", new()
        {
            ["idSincronizacao"] = Guid.NewGuid(), ["confirmado"] = true,
            ["produtoId"] = 1, ["quantidade"] = 20, ["custoUnitario"] = 3.5m, ["data"] = "2025-01-02"
        });
        Assert.Equal(esperado, resposta.StatusCode);
    }
}
