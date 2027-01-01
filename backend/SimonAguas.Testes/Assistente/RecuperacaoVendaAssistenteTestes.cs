using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimonAguas.API.Dados;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class RecuperacaoVendaAssistenteTestes
{
    private const string ClaimTrocaObrigatoria =
        "SimonAguas:TrocaObrigatoria";

    [Theory]
    [InlineData("proprietario", true, true)]
    [InlineData("outro_responsavel", true, false)]
    [InlineData("inexistente", true, false)]
    [InlineData("identificador_vazio", true, false)]
    [InlineData("sem_autenticacao", false, false)]
    [InlineData("conta_bloqueada", false, false)]
    [InlineData("selo_invalido", false, false)]
    [InlineData("senha_temporaria", false, false)]
    [InlineData("producao", false, false)]
    [InlineData("producao_habilitada", true, true)]
    [InlineData("producao_habilitada_conta_teste", false, false)]
    [InlineData("producao_habilitada_conta_nao_autorizada", false, false)]
    [InlineData("producao_habilitada_selo_invalido", false, false)]
    [InlineData("producao_habilitada_senha_temporaria", false, false)]
    [InlineData("producao_habilitada_outro_responsavel", true, false)]
    public async Task RecuperacaoRespeitaAutoriaESeguranca(
        string cenario,
        bool autorizadoEsperado,
        bool vendaEsperada)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = cenario.StartsWith("producao", StringComparison.Ordinal)
                    ? "Production"
                    : "Development"
            });

        builder.Services.AddLogging();
        builder.Services.Configure<ConfiguracaoAcessoAssistente>(o =>
            o.HabilitadoEmProducao = cenario.StartsWith("producao_habilitada", StringComparison.Ordinal));

        builder.Services.AddSingleton(new UsuariosAutorizados("lucas,rafael",
            builder.Environment.EnvironmentName == "Development"));
        builder.Services.AddHttpContextAccessor();

        builder.Services.AddScoped<ResponsavelInterceptor>();

        var nomeBanco = Guid.NewGuid().ToString();

        builder.Services.AddDbContext<SimonAguasContexto>(
            (servicos, options) =>
                options
                    .UseInMemoryDatabase(nomeBanco)
                    .AddInterceptors(
                        servicos.GetRequiredService<
                            ResponsavelInterceptor>()));

        builder.Services
            .AddIdentity<IdentityUser, IdentityRole>()
            .AddEntityFrameworkStores<SimonAguasContexto>();

        builder.Services
            .AddScoped<RecuperacaoVendaAssistenteServico>();

        await using var app = builder.Build();

        await using var escopo =
            app.Services.CreateAsyncScope();

        var servicos = escopo.ServiceProvider;

        var banco = servicos
            .GetRequiredService<SimonAguasContexto>();

        var usuarios = servicos
            .GetRequiredService<UserManager<IdentityUser>>();

        var login = servicos
            .GetRequiredService<SignInManager<IdentityUser>>();

        var acesso = servicos
            .GetRequiredService<IHttpContextAccessor>();

        var contextoAnterior = acesso.HttpContext;

        try
        {
            var contexto = new DefaultHttpContext
            {
                RequestServices = servicos
            };

            acesso.HttpContext = contexto;

            var dono = new IdentityUser
            {
                UserName = cenario switch
                {
                    "producao_habilitada_conta_teste" => "simonaguas",
                    "producao_habilitada_conta_nao_autorizada" => "sem-autorizacao",
                    _ => "lucas"
                },
                LockoutEnabled = true
            };

            var outro = new IdentityUser
            {
                UserName = "rafael",
                LockoutEnabled = true
            };

            Assert.True(
                (await usuarios.CreateAsync(dono)).Succeeded);

            Assert.True(
                (await usuarios.CreateAsync(outro)).Succeeded);

            var principalDono =
                await login.CreateUserPrincipalAsync(dono);

            contexto.User = principalDono;

            var cliente = new Cliente
            {
                Nome = "Cliente Fictício",
                IdSincronizacao = Guid.NewGuid(),
                Ativo = true
            };

            banco.Clientes.Add(cliente);

            await banco.SaveChangesAsync();

            var identificador = Guid.NewGuid();

            var venda = new Venda
            {
                IdSincronizacao = identificador,
                ClienteId = cliente.Id,
                Cliente = cliente,
                DataVenda = DateTime.UtcNow,
                ValorTotal = 12m,
                Entrega = true,
                EntregaAcompanhada = true,
                VaziosDevolvidos = 2
            };

            banco.Vendas.Add(venda);

            await banco.SaveChangesAsync();

            Assert.Equal(dono.Id, venda.ResponsavelId);

            var vendaId = venda.Id;

            // Descarta entidades rastreadas para garantir
            // que a recuperação consulte o banco.
            banco.ChangeTracker.Clear();

            dono = await usuarios.FindByIdAsync(dono.Id)
                ?? throw new InvalidOperationException(
                    "Usuario de teste nao encontrado.");

            outro = await usuarios.FindByIdAsync(outro.Id)
                ?? throw new InvalidOperationException(
                    "Segundo usuario de teste nao encontrado.");

            switch (cenario)
            {
                case "producao_habilitada_outro_responsavel":
                case "outro_responsavel":

                    contexto.User =
                        await login.CreateUserPrincipalAsync(outro);

                    break;

                case "sem_autenticacao":

                    contexto.User = new ClaimsPrincipal(
                        new ClaimsIdentity());

                    break;

                case "conta_bloqueada":

                    Assert.True(
                        (await usuarios.SetLockoutEndDateAsync(
                            dono,
                            DateTimeOffset.UtcNow.AddMinutes(15)))
                        .Succeeded);

                    break;

                case "producao_habilitada_selo_invalido":
                case "selo_invalido":

                    Assert.True(
                        (await usuarios.UpdateSecurityStampAsync(
                            dono)).Succeeded);

                    break;

                case "producao_habilitada_senha_temporaria":
                case "senha_temporaria":

                    Assert.True(
                        (await usuarios.AddClaimAsync(
                            dono,
                            new Claim(
                                ClaimTrocaObrigatoria, "1")))
                        .Succeeded);

                    contexto.User =
                        await login.CreateUserPrincipalAsync(dono);

                    break;

                case "inexistente":

                    identificador = Guid.NewGuid();

                    break;

                case "identificador_vazio":

                    identificador = Guid.Empty;

                    break;
            }

            var recuperacao = servicos
                .GetRequiredService<
                    RecuperacaoVendaAssistenteServico>();

            var resultado =
                await recuperacao.RecuperarAsync(identificador);

            Assert.Equal(
                autorizadoEsperado,
                resultado.Autorizado);

            Assert.Equal(
                vendaEsperada,
                resultado.Venda is not null);

            if (vendaEsperada)
            {
                Assert.Equal(vendaId, resultado.Venda!.Id);

                Assert.Equal(
                    identificador,
                    resultado.Venda.IdSincronizacao);

                Assert.Equal(
                    dono.Id,
                    resultado.Venda.ResponsavelId);

                Assert.Equal(
                    12m,
                    resultado.Venda.ValorTotal);
            }

            // A recuperação não pode criar outra venda
            // nem gerar operações comerciais adicionais.
            Assert.Equal(
                1,
                await banco.Vendas.CountAsync());

            Assert.Equal(
                0,
                await banco.Pagamentos.CountAsync());

            Assert.Equal(
                0,
                await banco.ContasReceber.CountAsync());

            Assert.Equal(
                0,
                await banco.MovimentacoesEstoque.CountAsync());

            var persistida = await banco.Vendas
                .AsNoTracking()
                .SingleAsync();

            Assert.Equal(vendaId, persistida.Id);
            Assert.Equal(12m, persistida.ValorTotal);
            Assert.Equal(dono.Id, persistida.ResponsavelId);
        }
        finally
        {
            acesso.HttpContext = contextoAnterior;
        }
    }
}
