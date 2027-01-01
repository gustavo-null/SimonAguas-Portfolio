using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SimonAguas.API.Controllers;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class QuitacaoPersistenteAssistenteTestes
{
    private const string ClaimTrocaObrigatoria = "SimonAguas:TrocaObrigatoria";

    private sealed record DadosTeste(
        SimonAguasContexto Banco,
        UserManager<IdentityUser> Usuarios,
        SignInManager<IdentityUser> Login,
        DefaultHttpContext Contexto,
        IdentityUser Dono,
        IdentityUser Outro,
        int ClienteId,
        int ContaId,
        int VendaId,
        IQuitacaoAssistenteServico Servico);

    // Usa as implementações reais. Os dois tipos são internos à API;
    // registrá-los via seus tipos permite testar a interface pública sem
    // ampliar a visibilidade do fluxo comercial na aplicação.
    private static async Task ComBancoAsync(
        string ambiente, Func<DadosTeste, Task> executar)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = ambiente == "ProductionHabilitada" ? "Production" : ambiente
        });

        builder.Services.Configure<ConfiguracaoAcessoAssistente>(o =>
            o.HabilitadoEmProducao = ambiente == "ProductionHabilitada");
        builder.Services.AddSingleton(new UsuariosAutorizados("lucas,rafael",
            builder.Environment.EnvironmentName == "Development"));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ResponsavelInterceptor>();
        var nomeBanco = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<SimonAguasContexto>((servicos, options) =>
            options.UseInMemoryDatabase(nomeBanco)
                .AddInterceptors(servicos.GetRequiredService<ResponsavelInterceptor>()));

        builder.Services.AddIdentity<IdentityUser, IdentityRole>()
            .AddEntityFrameworkStores<SimonAguasContexto>();

        builder.Services.AddScoped<ContaReceberServico>();
        builder.Services.AddScoped<EmprestimoServico>();
        builder.Services.AddScoped<VendaServico>();
        builder.Services.AddScoped<EstoqueServico>();
        builder.Services.AddScoped<ClienteCadastroServico>();
        builder.Services.AddScoped<ConsultaClienteAssistenteServico>();
        builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);

        var assembly = typeof(IQuitacaoAssistenteServico).Assembly;
        builder.Services.AddScoped(assembly.GetType(
            "SimonAguas.API.Servicos.Assistente.OperacoesPendentesAssistenteServico",
            throwOnError: true)!);
        builder.Services.AddScoped(typeof(IQuitacaoAssistenteServico), assembly.GetType(
            "SimonAguas.API.Servicos.Assistente.QuitacaoAssistenteServico",
            throwOnError: true)!);

        await using var app = builder.Build();
        await using var escopo = app.Services.CreateAsyncScope();
        var servicos = escopo.ServiceProvider;
        var banco = servicos.GetRequiredService<SimonAguasContexto>();
        var usuarios = servicos.GetRequiredService<UserManager<IdentityUser>>();
        var login = servicos.GetRequiredService<SignInManager<IdentityUser>>();
        var acesso = servicos.GetRequiredService<IHttpContextAccessor>();
        var anterior = acesso.HttpContext;

        try
        {
            var contexto = new DefaultHttpContext { RequestServices = servicos };
            acesso.HttpContext = contexto;

            var dono = new IdentityUser { UserName = "lucas", LockoutEnabled = true };
            var outro = new IdentityUser { UserName = "rafael", LockoutEnabled = true };
            Assert.True((await usuarios.CreateAsync(dono)).Succeeded);
            Assert.True((await usuarios.CreateAsync(outro)).Succeeded);
            contexto.User = await login.CreateUserPrincipalAsync(dono);

            var cliente = new Cliente
            {
                Nome = "João Teste",
                IdSincronizacao = Guid.NewGuid(),
                Ativo = true
            };
            banco.Clientes.Add(cliente);
            await banco.SaveChangesAsync();

            var venda = new Venda
            {
                IdSincronizacao = Guid.NewGuid(),
                ClienteId = cliente.Id,
                Cliente = cliente,
                DataVenda = DateTime.UtcNow.AddDays(-1),
                ValorTotal = 18m,
                Entrega = false,
                EntregaAcompanhada = false,
                VaziosDevolvidos = 2
            };
            banco.Vendas.Add(venda);
            await banco.SaveChangesAsync();

            var conta = new ContaReceber
            {
                IdSincronizacao = Guid.NewGuid(),
                VendaId = venda.Id,
                Venda = venda,
                TipoPendencia = TipoPendencia.PixPendente,
                DataVencimento = DateTime.UtcNow.Date.AddDays(1)
            };
            banco.ContasReceber.Add(conta);
            await banco.SaveChangesAsync();

            var dados = new DadosTeste(banco, usuarios, login, contexto, dono, outro,
                cliente.Id, conta.Id, venda.Id,
                servicos.GetRequiredService<IQuitacaoAssistenteServico>());

            banco.ChangeTracker.Clear();
            await executar(dados);
        }
        finally
        {
            acesso.HttpContext = anterior;
        }
    }

    [Theory]
    [InlineData("Production", false)]
    [InlineData("ProductionHabilitada", true)]
    public Task EntregaEmProducaoRespeitaAtivacaoConfirmacaoEIdempotencia(
        string ambiente, bool habilitado) =>
        ComBancoAsync(ambiente, async dados =>
        {
            var venda = (await dados.Banco.Vendas.FindAsync(dados.VendaId))!;
            venda.Entrega = true;
            venda.EntregaAcompanhada = true;
            await dados.Banco.SaveChangesAsync();
            dados.Banco.ChangeTracker.Clear();

            var servicos = dados.Contexto.RequestServices;
            var controller = new EntregasController(dados.Banco,
                servicos.GetRequiredService<IOptions<ConfiguracaoAcessoAssistente>>())
            {
                ControllerContext = new ControllerContext { HttpContext = dados.Contexto }
            };
            var env = servicos.GetRequiredService<IWebHostEnvironment>();
            var entrada = new EntregasController.ConfirmarEntregaAssistenteDto
                { ClienteId = dados.ClienteId, Confirmado = false };

            var semConfirmacao = await controller.ConfirmarAssistente(dados.VendaId,
                entrada, env, dados.Servico, default);
            if (!habilitado)
            {
                Assert.IsType<NotFoundResult>(semConfirmacao);
                entrada.Confirmado = true;
                Assert.IsType<NotFoundResult>(await controller.ConfirmarAssistente(
                    dados.VendaId, entrada, env, dados.Servico, default));
                Assert.Null((await dados.Banco.Vendas.FindAsync(dados.VendaId))!.DataEntrega);
                return;
            }

            Assert.IsType<BadRequestObjectResult>(semConfirmacao);
            Assert.Null((await dados.Banco.Vendas.FindAsync(dados.VendaId))!.DataEntrega);
            entrada.Confirmado = true;
            entrada.ClienteId = dados.ClienteId + 1;
            Assert.IsType<NotFoundResult>(await controller.ConfirmarAssistente(
                dados.VendaId, entrada, env, dados.Servico, default));
            entrada.ClienteId = dados.ClienteId;
            Assert.IsType<OkObjectResult>(await controller.ConfirmarAssistente(
                dados.VendaId, entrada, env, dados.Servico, default));
            dados.Banco.ChangeTracker.Clear();
            var entregue = (await dados.Banco.Vendas.FindAsync(dados.VendaId))!;
            Assert.NotNull(entregue.DataEntrega);
            var primeira = entregue.DataEntrega;
            Assert.Equal(dados.Dono.UserName, entregue.EntreguePor);

            Assert.IsType<OkObjectResult>(await controller.ConfirmarAssistente(
                dados.VendaId, entrada, env, dados.Servico, default));
            dados.Banco.ChangeTracker.Clear();
            Assert.Equal(primeira, (await dados.Banco.Vendas.FindAsync(dados.VendaId))!.DataEntrega);
            Assert.Empty(await dados.Banco.Pagamentos.ToListAsync());
        });

    private static PrepararQuitacaoHttpDto Entrada(DadosTeste dados) => new()
    {
        Nome = "João Teste",
        ClienteId = dados.ClienteId,
        ClienteConfirmado = true,
        ContaId = dados.ContaId,
        ValorRecebido = 18m,
        FormaPagamento = FormaPagamento.Pix,
        Recebido = true
    };

    private static async Task<Pagamento> SimularPagamentoExistenteAsync(DadosTeste dados)
    {
        // Semeia um registro representando pagamento já gravado pelo
        // sistema. O provedor InMemory não implementa o FOR UPDATE do MySQL.
        var pagamento = new Pagamento
        {
            IdSincronizacao = Guid.NewGuid(),
            VendaId = dados.VendaId,
            Valor = 18m,
            FormaPagamento = FormaPagamento.Pix,
            DataPagamento = DateTime.UtcNow
        };
        dados.Banco.Pagamentos.Add(pagamento);
        await dados.Banco.SaveChangesAsync();
        Assert.Equal(dados.Dono.Id, pagamento.ResponsavelId);
        dados.Banco.ChangeTracker.Clear();
        return pagamento;
    }

    [Theory]
    [InlineData("proprietario", true, true)]
    [InlineData("outro_responsavel", true, false)]
    [InlineData("id_falsificado", false, false)]
    [InlineData("inexistente", true, false)]
    [InlineData("identificador_vazio", true, false)]
    [InlineData("sem_autenticacao", false, false)]
    [InlineData("conta_bloqueada", false, false)]
    [InlineData("selo_invalido", false, false)]
    [InlineData("senha_temporaria", false, false)]
    [InlineData("producao", false, false)]
    [InlineData("producao_habilitada", true, true)]
    [InlineData("producao_habilitada_selo_invalido", false, false)]
    [InlineData("producao_habilitada_senha_temporaria", false, false)]
    [InlineData("producao_habilitada_outro_responsavel", true, false)]
    public Task RecuperacaoRespeitaAutoriaESeguranca(
        string cenario, bool autorizadoEsperado, bool pagamentoEsperado) =>
        ComBancoAsync(cenario.StartsWith("producao_habilitada", StringComparison.Ordinal)
            ? "ProductionHabilitada" : cenario == "producao" ? "Production" : "Development", async dados =>
        {
            var persistido = await SimularPagamentoExistenteAsync(dados);
            var id = persistido.IdSincronizacao;
            var usuarioId = dados.Dono.Id;
            var dono = await dados.Usuarios.FindByIdAsync(dados.Dono.Id)
                ?? throw new InvalidOperationException("Usuário de teste não encontrado.");
            var outro = await dados.Usuarios.FindByIdAsync(dados.Outro.Id)
                ?? throw new InvalidOperationException("Segundo usuário não encontrado.");

            switch (cenario)
            {
                case "producao_habilitada_outro_responsavel":
                case "outro_responsavel":
                    dados.Contexto.User = await dados.Login.CreateUserPrincipalAsync(outro);
                    usuarioId = outro.Id;
                    break;
                case "id_falsificado":
                    dados.Contexto.User = await dados.Login.CreateUserPrincipalAsync(outro);
                    break;
                case "sem_autenticacao":
                    dados.Contexto.User = new ClaimsPrincipal(new ClaimsIdentity());
                    usuarioId = "";
                    break;
                case "conta_bloqueada":
                    Assert.True((await dados.Usuarios.SetLockoutEndDateAsync(
                        dono, DateTimeOffset.UtcNow.AddMinutes(15))).Succeeded);
                    break;
                case "producao_habilitada_selo_invalido":
                case "selo_invalido":
                    Assert.True((await dados.Usuarios.UpdateSecurityStampAsync(dono)).Succeeded);
                    break;
                case "producao_habilitada_senha_temporaria":
                case "senha_temporaria":
                    Assert.True((await dados.Usuarios.AddClaimAsync(dono,
                        new Claim(ClaimTrocaObrigatoria, "1"))).Succeeded);
                    dados.Contexto.User = await dados.Login.CreateUserPrincipalAsync(dono);
                    break;
                case "inexistente":
                    id = Guid.NewGuid();
                    break;
                case "identificador_vazio":
                    id = Guid.Empty;
                    break;
            }

            Assert.Equal(autorizadoEsperado,
                await dados.Servico.SessaoValidaAsync(usuarioId, default));

            // A autorização deve ser conferida inclusive no serviço,
            // sem depender do controller ou de uma revisão em memória.
            var recuperado = await dados.Servico.RecuperarAsync(usuarioId, id, default);
            Assert.Equal(pagamentoEsperado, recuperado is not null);

            if (pagamentoEsperado)
            {
                Assert.Equal(persistido.Id, recuperado!.Id);
                Assert.Equal(persistido.IdSincronizacao, recuperado.IdSincronizacao);
                Assert.Equal(dados.VendaId, recuperado.VendaId);
                Assert.Equal(18m, recuperado.Valor);
                Assert.Equal("Pix", recuperado.FormaPagamento);
                Assert.Equal("lucas", recuperado.RegistradoPor);
            }

            Assert.Equal(1, await dados.Banco.Pagamentos.CountAsync());
            Assert.Equal(1, await dados.Banco.Vendas.CountAsync());
            Assert.Equal(1, await dados.Banco.ContasReceber.CountAsync());
        });

    [Theory]
    [InlineData("valido")]
    [InlineData("sem_recebimento")]
    [InlineData("valor_inferior")]
    [InlineData("valor_superior")]
    [InlineData("conta_inexistente")]
    [InlineData("cliente_incorreto")]
    [InlineData("ja_quitada")]
    public Task PreparacaoUsaContaRealSemGravarPagamento(string cenario) =>
        ComBancoAsync("Development", async dados =>
        {
            var dto = Entrada(dados);
            switch (cenario)
            {
                case "sem_recebimento": dto.Recebido = false; break;
                case "valor_inferior": dto.ValorRecebido = 9m; break;
                case "valor_superior": dto.ValorRecebido = 19m; break;
                case "conta_inexistente": dto.ContaId = int.MaxValue; break;
                case "cliente_incorreto": dto.ClienteId = int.MaxValue; break;
                case "ja_quitada": await SimularPagamentoExistenteAsync(dados); break;
            }

            var resultado = await dados.Servico.PrepararAsync(dto, default);
            Assert.Equal(cenario == "valido", resultado.Dados is not null);

            if (cenario == "valido")
            {
                Assert.Null(resultado.Erro);
                Assert.Equal(dados.ContaId, resultado.Dados!.ContaId);
                Assert.Equal(dados.VendaId, resultado.Dados.VendaId);
                Assert.Equal(dados.ClienteId, resultado.Dados.ClienteId);
                Assert.Equal(18m, resultado.Dados.SaldoPendente);
                Assert.Equal(FormaPagamento.Pix, resultado.Dados.FormaPagamento);
                Assert.NotEqual(Guid.Empty, resultado.Dados.ContaIdSincronizacao);
            }

            Assert.Equal(cenario == "ja_quitada" ? 1 : 0,
                await dados.Banco.Pagamentos.CountAsync());
        });

    [Fact]
    public Task AlteracaoDeSaldoDepoisDaRevisaoBloqueiaEscrita() =>
        ComBancoAsync("Development", async dados =>
        {
            var preparada = await dados.Servico.PrepararAsync(Entrada(dados), default);
            Assert.NotNull(preparada.Dados);
            using var store = new QuitacoesHttpAssistenteServico(TimeProvider.System);
            var revisao = store.Criar(dados.Dono.Id, preparada.Dados)!;

            // Outro canal quitou a conta enquanto a revisão estava aberta.
            await SimularPagamentoExistenteAsync(dados);

            var resultado = await dados.Servico.RegistrarAsync(revisao, default);
            Assert.Null(resultado.Pagamento);
            Assert.NotNull(resultado.Erro);
            Assert.False(resultado.JaExistia);

            Assert.Equal(1, await dados.Banco.Pagamentos.CountAsync());
            Assert.False(await dados.Banco.Pagamentos.AnyAsync(
                p => p.IdSincronizacao == revisao.Id));
        });
}
