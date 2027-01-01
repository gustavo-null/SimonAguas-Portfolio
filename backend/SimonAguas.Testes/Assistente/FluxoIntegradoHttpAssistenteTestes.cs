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
using System.Globalization;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class FluxoIntegradoHttpAssistenteTestes
{
    private const string Dono = "funcionario-teste";
    private const string Rota = "/api/assistente";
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

        public Task<string> GerarRespostaAsync(string instrucao, string mensagem,
            CancellationToken cancellationToken = default, bool retornarJson = false)
        {
            Chamadas++;
            Mensagem = mensagem;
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
        PreviaHttpAssistenteServico store, IaFalsa fake)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = "Development"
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
        builder.Services.AddSingleton(new UsuariosAutorizados(null,
            true));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton(store);
        builder.Services.AddSingleton<IServicoInteligenciaArtificial>(fake);
        builder.Services.AddScoped<ValidadorPedidoServico>();
        builder.Services.AddScoped<InterpretacaoPedidoServico>();

        builder.Services.AddScoped<VendaServico>();
        builder.Services.AddScoped<ClienteCadastroServico>();
        builder.Services.AddScoped<ConsultaClienteAssistenteServico>();
        builder.Services.AddScoped<PreparacaoItensAssistenteServico>();
        builder.Services.AddScoped<MontagemRascunhoVendaServico>();
        builder.Services.AddScoped<CadastroClienteAssistenteServico>();
        builder.Services.AddScoped<RegistroClienteAssistenteServico>();
        builder.Services.AddScoped<PreparacaoRegistroVendaAssistenteServico>();
        builder.Services.AddScoped<RegistroVendaAssistenteServico>();
        builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        builder.Services.AdicionarLimitesHttpSimon();

        var app = builder.Build();
        await using (var escopo = app.Services.CreateAsyncScope())
        {
            var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
            await banco.Database.EnsureCreatedAsync();
            banco.Clientes.Add(new Cliente
            {
                Id = 1, Nome = "Luiza Fictícia", Telefone = "88900000002",
                Endereco = "Rua das Flores, 85", Ativo = true,
                IdSincronizacao = Guid.NewGuid()
            });
            banco.Produtos.Add(new Produto
            {
                Id = 1, Nome = "Demoágua", Ativo = true,
                PrecoTroca = 6m, PrecoCompleto = 26m,
                IdSincronizacao = Guid.NewGuid()
            });
            await banco.SaveChangesAsync();
        }

        app.UseRouting();
        app.UseRateLimiter();
        app.UseAuthentication();
        // Identidade simulada somente no host de testes.
        app.Use(async (ctx, proximo) =>
        {
            var usuario = ctx.Request.Headers["X-Usuario-Teste"] == "outro"
                ? "outro-funcionario" : Dono;
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity(
                new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, usuario),
                    new Claim(ClaimTypes.Name, usuario)
                }, "Teste"));
            await proximo();
        });
        app.UseAuthorization();
        app.MapGet("/teste/csrf", (HttpContext ctx, IAntiforgery antiforgery) =>
            Results.Text(antiforgery.GetAndStoreTokens(ctx).RequestToken!));
        app.MapControllers();
        await app.StartAsync();
        return app;
    }

    // Cada requisição usa cookies e token CSRF do próprio usuário simulado.
    private static async Task<HttpResponseMessage> EnviarAsync(
        HttpClient cliente, HttpMethod metodo, string rota,
        object? corpo = null, bool outro = false)
    {
        using var solicitarCsrf = new HttpRequestMessage(HttpMethod.Get, "/teste/csrf");
        if (outro) solicitarCsrf.Headers.Add("X-Usuario-Teste", "outro");
        using var respostaCsrf = await cliente.SendAsync(solicitarCsrf);
        respostaCsrf.EnsureSuccessStatusCode();
        var token = await respostaCsrf.Content.ReadAsStringAsync();
        var cookie = respostaCsrf.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

        using var requisicao = new HttpRequestMessage(metodo, rota);
        if (outro) requisicao.Headers.Add("X-Usuario-Teste", "outro");
        requisicao.Headers.TryAddWithoutValidation("Cookie", cookie);
        requisicao.Headers.Add("X-CSRF-TOKEN", token);

        if (corpo is not null)
            requisicao.Content = new StringContent(JsonSerializer.Serialize(corpo),
                Encoding.UTF8, "application/json");

        return await cliente.SendAsync(requisicao);
    }

    private static async Task<JsonElement> OkAsync(HttpClient cliente,
        HttpMethod metodo, string rota, object? corpo = null)
    {
        using var resposta = await EnviarAsync(cliente, metodo, rota, corpo);
        var texto = await resposta.Content.ReadAsStringAsync();
        Assert.True(resposta.StatusCode == HttpStatusCode.OK,
            $"HTTP {(int)resposta.StatusCode} em {rota}: {texto}");
        using var json = JsonDocument.Parse(texto);
        return json.RootElement.Clone();
    }

    private static async Task ConferirBancoAsync(WebApplication app, int clientes)
    {
        await using var escopo = app.Services.CreateAsyncScope();
        var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
        Assert.Equal(clientes, await banco.Clientes.CountAsync());
        Assert.Equal(0, await banco.Vendas.CountAsync());
        Assert.Equal(0, await banco.Pagamentos.CountAsync());
        Assert.Equal(0, await banco.ContasReceber.CountAsync());
        Assert.Equal(0, await banco.EmprestimosGarrafao.CountAsync());
        Assert.Equal(0, await banco.DevolucoesGarrafao.CountAsync());
        Assert.Equal(0, await banco.MovimentacoesEstoque.CountAsync());
    }

    [Theory]
    [InlineData("existente")]
    [InlineData("novo")]
    [InlineData("preco_alterado")]
    public async Task FluxoHttpDaPreviaARevisaoFinal(string cenario)
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var ia = new IaFalsa();
        await using var app = await CriarServidorAsync(store, ia);
        using var cliente = app.GetTestClient();
        cliente.BaseAddress = new Uri("https://localhost");

        var novo = cenario == "novo";
        var nome = novo ? "Pessoa Nova" : "Luiza Fictícia";
        var endereco = novo ? "Rua Nova" : "Rua das Flores, 85";
        var texto = novo
            ? Texto.Replace("Luiza Fictícia", nome)
                .Replace("90000-0002", "90000-0009")
                .Replace("Rua das Flores, 85", endereco)
            : Texto;

        var previa = await OkAsync(cliente, HttpMethod.Post, Rota + "/previas",
            new { texto });
        Assert.True(previa.GetProperty("somenteRevisao").GetBoolean());
        Assert.Equal(0, ia.Chamadas);
        var previaId = previa.GetProperty("previaId").GetGuid();
        var interpretacao = await OkAsync(cliente, HttpMethod.Post,
            $"{Rota}/previas/{previaId}/interpretar", new { autorizado = true });
        Assert.Equal(1, ia.Chamadas);
        Assert.DoesNotContain(nome, ia.Mensagem!);
        Assert.DoesNotContain(endereco, ia.Mensagem!);
        Assert.DoesNotContain("90000", ia.Mensagem!);
        var id = interpretacao.GetProperty("interpretacaoId").GetGuid();

        // Uma interpretação não pertence a outro operador.
        using (var alheia = await EnviarAsync(cliente, HttpMethod.Post,
            Rota + "/rascunhos", new { interpretacaoId = id }, outro: true))
            Assert.Equal(HttpStatusCode.NotFound, alheia.StatusCode);

        var aberto = await OkAsync(cliente, HttpMethod.Post, Rota + "/rascunhos",
            new { interpretacaoId = id });
        Assert.Equal(id, aberto.GetProperty("rascunhoId").GetGuid());
        var versao = aberto.GetProperty("versao").GetInt64();
        Assert.Equal(1L, versao);
        Assert.Equal(JsonValueKind.Null, aberto.GetProperty("rascunho").GetProperty("cliente").ValueKind);
        await ConferirBancoAsync(app, 1);

        int clienteId;
        if (novo)
        {
            var proposta = await OkAsync(cliente, HttpMethod.Post,
                Rota + "/clientes/revisar-cadastro", new
                {
                    rascunhoId = id, versao, nome, telefone = "88900000009",
                    endereco, entrega = true
                });
            Assert.True(proposta.GetProperty("cadastroProposto")
                .GetProperty("revisaoCompleta").GetBoolean());
            versao = proposta.GetProperty("versao").GetInt64();
            await ConferirBancoAsync(app, 1);

            var cadastrado = await OkAsync(cliente, HttpMethod.Post,
                Rota + "/clientes/cadastrar", new
                {
                    rascunhoId = id, versao, confirmado = true
                });
            clienteId = cadastrado.GetProperty("cliente").GetProperty("id").GetInt32();
            Assert.NotEqual(1, clienteId);
            Assert.Equal("cadastrado", cadastrado.GetProperty("situacao").GetString());
            using (var repetido = await EnviarAsync(cliente, HttpMethod.Post,
                Rota + "/clientes/cadastrar", new { rascunhoId = id, versao, confirmado = true }))
                Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
            versao = cadastrado.GetProperty("versao").GetInt64();
            await ConferirBancoAsync(app, 2);
        }
        else
        {
            clienteId = 1;
            var confirmado = await OkAsync(cliente, HttpMethod.Post,
                Rota + "/clientes/confirmar",
                new { rascunhoId = id, versao, clienteId, confirmado = true });
            versao = confirmado.GetProperty("versao").GetInt64();
        }

        var vencimento = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3).AddDays(1))
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var dados = new
        {
            versao, entrega = true, recebimentoConfirmado = true, endereco,
            pagamento = 4, vencimento, vaziosDevolvidos = 1,
            itens = new[] { new { produtoId = 1, quantidade = 2, modalidade = 1,
                precoExibidoConfirmado = 6m } }
        };
        var editado = await OkAsync(cliente, HttpMethod.Put, $"{Rota}/rascunhos/{id}", dados);
        var revisao = editado.GetProperty("revisao");
        Assert.True(revisao.GetProperty("revisaoCompleta").GetBoolean());
        Assert.Equal(12m, revisao.GetProperty("total").GetDecimal());
        Assert.Equal(1, revisao.GetProperty("emprestimosEstimados").GetProperty("1").GetInt32());
        Assert.False(editado.GetProperty("podeRegistrar").GetBoolean());
        Assert.Equal(clienteId, editado.GetProperty("rascunho").GetProperty("cliente")
            .GetProperty("id").GetInt32());
        var versaoAtual = editado.GetProperty("versao").GetInt64();
        Assert.Equal(versao + 1, versaoAtual);

        // Mesmo uma revisão completa não é uma autorização de gravação.
        using (var semConfirmacao = await EnviarAsync(cliente, HttpMethod.Post,
            Rota + "/vendas/registrar", new
            {
                rascunhoId = id, versao = versaoAtual, confirmado = false
            }))
            Assert.Equal(HttpStatusCode.BadRequest, semConfirmacao.StatusCode);

        if (cenario == "preco_alterado")
        {
            await using var escopo = app.Services.CreateAsyncScope();
            var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
            (await banco.Produtos.FindAsync(1))!.PrecoTroca = 7m;
            await banco.SaveChangesAsync();
            var reconsultado = await OkAsync(cliente, HttpMethod.Get, $"{Rota}/rascunhos/{id}");
            Assert.Equal(14m, reconsultado.GetProperty("revisao").GetProperty("total").GetDecimal());
            Assert.False(reconsultado.GetProperty("revisao")
                .GetProperty("revisaoCompleta").GetBoolean());
        }

        await ConferirBancoAsync(app, novo ? 2 : 1);
        using (var descartado = await EnviarAsync(cliente, HttpMethod.Delete,
            $"{Rota}/rascunhos/{id}?versao={versaoAtual}"))
            Assert.Equal(HttpStatusCode.NoContent, descartado.StatusCode);
        using (var encerrado = await EnviarAsync(cliente, HttpMethod.Get, $"{Rota}/rascunhos/{id}"))
            Assert.Equal(HttpStatusCode.NotFound, encerrado.StatusCode);
        Assert.Equal(1, ia.Chamadas);
        await ConferirBancoAsync(app, novo ? 2 : 1);
    }
}
