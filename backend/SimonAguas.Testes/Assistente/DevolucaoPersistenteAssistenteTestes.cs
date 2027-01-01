using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Emprestimos;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class DevolucaoPersistenteAssistenteTestes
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
        int EmprestimoId,
        int ProdutoId,
        EmprestimoServico Oficial,
        IDevolucaoAssistenteServico Servico);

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

        var assembly = typeof(IDevolucaoAssistenteServico).Assembly;
        builder.Services.AddScoped(assembly.GetType(
            "SimonAguas.API.Servicos.Assistente.OperacoesPendentesAssistenteServico",
            throwOnError: true)!);
        builder.Services.AddScoped(typeof(IDevolucaoAssistenteServico), assembly.GetType(
            "SimonAguas.API.Servicos.Assistente.DevolucaoAssistenteServico",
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

            var produto = new Produto
            {
                Nome = "Demoágua",
                IdSincronizacao = Guid.NewGuid(),
                PrecoTroca = 6m,
                Ativo = true
            };
            banco.Produtos.Add(produto);
            await banco.SaveChangesAsync();

            var oficial = servicos.GetRequiredService<EmprestimoServico>();
            var anotacao = await oficial.AnotarAsync(new AnotacaoDto(
                Guid.NewGuid(), cliente.Id, produto.Id, 2));
            Assert.Equal(201, anotacao.Codigo);
            Assert.NotNull(anotacao.EmprestimoId);

            var dados = new DadosTeste(banco, usuarios, login, contexto, dono, outro,
                cliente.Id, anotacao.EmprestimoId.Value, produto.Id, oficial,
                servicos.GetRequiredService<IDevolucaoAssistenteServico>());

            banco.ChangeTracker.Clear();
            await executar(dados);
        }
        finally
        {
            acesso.HttpContext = anterior;
        }
    }

    private static PrepararDevolucaoHttpDto Entrada(DadosTeste dados) => new()
    {
        Nome = "João Teste",
        ClienteId = dados.ClienteId,
        ClienteConfirmado = true,
        EmprestimoId = dados.EmprestimoId,
        ProdutoId = dados.ProdutoId,
        SaldoConferido = 2,
        Quantidade = 1,
        Recebido = true
    };

    private static async Task<DevolucaoGarrafao> RegistrarOficialAsync(
        DadosTeste dados, int quantidade = 1, int saldoEsperado = 2)
    {
        dados.Banco.ChangeTracker.Clear();
        var chave = Guid.NewGuid();
        var resultado = await dados.Oficial.DevolverAsync(
            dados.EmprestimoId, new DevolverDto(chave, dados.ProdutoId, quantidade),
            saldoEsperado);
        Assert.Equal(201, resultado.Codigo);
        dados.Banco.ChangeTracker.Clear();
        var devolucao = await dados.Banco.DevolucoesGarrafao.AsNoTracking()
            .SingleAsync(d => d.IdSincronizacao == chave);
        Assert.Equal(dados.Dono.Id, devolucao.ResponsavelId);
        return devolucao;
    }

    private static async Task<int> SaldoAsync(DadosTeste dados) =>
        await dados.Banco.EmprestimosGarrafao.AsNoTracking()
            .Where(e => e.Id == dados.EmprestimoId).Select(e => e.Saldo).SingleAsync();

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
        string cenario, bool autorizadoEsperado, bool registroEsperado) =>
        ComBancoAsync(cenario.StartsWith("producao_habilitada", StringComparison.Ordinal)
            ? "ProductionHabilitada" : cenario == "producao" ? "Production" : "Development", async dados =>
        {
            var persistido = await RegistrarOficialAsync(dados);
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
            Assert.Equal(registroEsperado, recuperado is not null);

            if (registroEsperado)
            {
                Assert.Equal(persistido.Id, recuperado!.Id);
                Assert.Equal(persistido.IdSincronizacao, recuperado.IdSincronizacao);
                Assert.Equal(dados.EmprestimoId, recuperado.EmprestimoId);
                Assert.Equal(dados.ClienteId, recuperado.ClienteId);
                Assert.Equal(dados.ProdutoId, recuperado.ProdutoId);
                Assert.Equal(1, recuperado.Quantidade);
                Assert.Equal(DateTimeKind.Utc, recuperado.DataDevolucao.Kind);
                Assert.Equal("lucas", recuperado.RegistradoPor);
            }

            Assert.Equal(1, await dados.Banco.DevolucoesGarrafao.CountAsync());
            Assert.Equal(1, await dados.Banco.EmprestimosGarrafao.CountAsync());
            Assert.Equal(1, await SaldoAsync(dados));
        });

    [Theory]
    [InlineData("valido_parcial")]
    [InlineData("valido_integral")]
    [InlineData("sem_recebimento")]
    [InlineData("sem_cliente_confirmado")]
    [InlineData("quantidade_zero")]
    [InlineData("quantidade_superior")]
    [InlineData("marca_incorreta")]
    [InlineData("saldo_alterado")]
    [InlineData("emprestimo_inexistente")]
    [InlineData("cliente_incorreto")]
    [InlineData("emprestimo_de_outro_cliente")]
    [InlineData("encerrado")]
    public Task PreparacaoUsaEmprestimoRealSemGravarDevolucao(string cenario) =>
        ComBancoAsync("Development", async dados =>
        {
            var dto = Entrada(dados);
            switch (cenario)
            {
                case "valido_integral": dto.Quantidade = 2; break;
                case "sem_recebimento": dto.Recebido = false; break;
                case "sem_cliente_confirmado": dto.ClienteConfirmado = false; break;
                case "quantidade_zero": dto.Quantidade = 0; break;
                case "quantidade_superior": dto.Quantidade = 3; break;
                case "marca_incorreta":
                    var outroProduto = new Produto
                    {
                        Nome = "Testeágua", IdSincronizacao = Guid.NewGuid(),
                        Ativo = true, PrecoTroca = 6m
                    };
                    dados.Banco.Produtos.Add(outroProduto);
                    await dados.Banco.SaveChangesAsync();
                    dto.ProdutoId = outroProduto.Id;
                    break;
                case "saldo_alterado": await RegistrarOficialAsync(dados); break;
                case "emprestimo_inexistente": dto.EmprestimoId = int.MaxValue; break;
                case "cliente_incorreto": dto.ClienteId = int.MaxValue; break;
                case "emprestimo_de_outro_cliente":
                    var outroCliente = new Cliente
                    {
                        Nome = "Maria Fictícia", IdSincronizacao = Guid.NewGuid(), Ativo = true
                    };
                    dados.Banco.Clientes.Add(outroCliente);
                    await dados.Banco.SaveChangesAsync();
                    dto.ClienteId = outroCliente.Id;
                    dto.Nome = outroCliente.Nome;
                    break;
                case "encerrado": await RegistrarOficialAsync(dados, 2); break;
            }

            var quantidadeAntes = await dados.Banco.DevolucoesGarrafao.CountAsync();
            var saldoAntes = await SaldoAsync(dados);
            var resultado = await dados.Servico.PrepararAsync(dto, default);
            var valido = cenario is "valido_parcial" or "valido_integral";
            Assert.Equal(valido, resultado.Dados is not null);

            if (valido)
            {
                Assert.Null(resultado.Erro);
                Assert.Equal(dados.EmprestimoId, resultado.Dados!.EmprestimoId);
                Assert.Equal(dados.ClienteId, resultado.Dados.ClienteId);
                Assert.Equal(dados.ProdutoId, resultado.Dados.ProdutoId);
                Assert.Equal("Demoágua", resultado.Dados.NomeProduto);
                Assert.Equal(2, resultado.Dados.SaldoPendente);
                Assert.Equal(dto.Quantidade, resultado.Dados.Quantidade);
                Assert.NotEqual(Guid.Empty, resultado.Dados.EmprestimoIdSincronizacao);
            }

            Assert.Equal(quantidadeAntes, await dados.Banco.DevolucoesGarrafao.CountAsync());
            Assert.Equal(saldoAntes, await SaldoAsync(dados));
        });

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public Task RegistroRealBaixaSomenteAQuantidadeConfirmada(int quantidade) =>
        ComBancoAsync("Development", async dados =>
        {
            var dto = Entrada(dados);
            dto.Quantidade = quantidade;
            var preparada = await dados.Servico.PrepararAsync(dto, default);
            Assert.NotNull(preparada.Dados);
            using var store = new DevolucoesHttpAssistenteServico(TimeProvider.System);
            var revisao = store.Criar(dados.Dono.Id, preparada.Dados)!;
            Assert.Equal(ResultadoConsumoDevolucao.Ok,
                store.Consumir(dados.Dono.Id, revisao.Id, revisao.Versao, out var consumida));

            var resultado = await dados.Servico.RegistrarAsync(consumida!, default);
            Assert.Null(resultado.Erro);
            var registro = Assert.IsType<RegistroDevolucaoAssistenteDto>(resultado.Devolucao);
            Assert.False(resultado.JaExistia);
            Assert.Equal(revisao.Id, registro.IdSincronizacao);
            Assert.Equal(quantidade, registro.Quantidade);
            Assert.Equal(dados.EmprestimoId, registro.EmprestimoId);
            Assert.Equal("lucas", registro.RegistradoPor);
            Assert.Equal(2 - quantidade, await SaldoAsync(dados));
            Assert.Equal(1, await dados.Banco.DevolucoesGarrafao.CountAsync());
            Assert.Equal(0, await dados.Banco.Pagamentos.CountAsync());
            Assert.Equal(0, await dados.Banco.Vendas.CountAsync());

            dados.Banco.ChangeTracker.Clear();
            using var novoStore = new DevolucoesHttpAssistenteServico(TimeProvider.System);
            Assert.Null(novoStore.Obter(dados.Dono.Id, revisao.Id));
            var recuperado = await dados.Servico.RecuperarAsync(dados.Dono.Id, revisao.Id, default);
            Assert.Equal(registro, recuperado);

            // Reenvio da mesma chave pelo serviço oficial não baixa outra vez.
            var repetido = await dados.Oficial.DevolverAsync(dados.EmprestimoId,
                new DevolverDto(revisao.Id, dados.ProdutoId, quantidade), 2);
            Assert.Equal(200, repetido.Codigo);
            Assert.Equal(2 - quantidade, await SaldoAsync(dados));
            Assert.Equal(1, await dados.Banco.DevolucoesGarrafao.CountAsync());
        });

    [Fact]
    public Task AlteracaoDeSaldoDepoisDaRevisaoBloqueiaEscrita() =>
        ComBancoAsync("Development", async dados =>
        {
            var preparada = await dados.Servico.PrepararAsync(Entrada(dados), default);
            Assert.NotNull(preparada.Dados);
            using var store = new DevolucoesHttpAssistenteServico(TimeProvider.System);
            var revisao = store.Criar(dados.Dono.Id, preparada.Dados)!;
            await RegistrarOficialAsync(dados);
            var resultado = await dados.Servico.RegistrarAsync(revisao, default);
            Assert.Null(resultado.Devolucao);
            Assert.NotNull(resultado.Erro);
            Assert.False(resultado.JaExistia);
            Assert.Equal(1, await SaldoAsync(dados));
            Assert.Equal(1, await dados.Banco.DevolucoesGarrafao.CountAsync());
            Assert.False(await dados.Banco.DevolucoesGarrafao.AnyAsync(
                d => d.IdSincronizacao == revisao.Id));
        });

    [Fact]
    public Task ComprovanteNaoMudaQuandoOutraDevolucaoEncerraEmprestimo() =>
        ComBancoAsync("Development", async dados =>
        {
            var primeiro = await RegistrarOficialAsync(dados);
            var antes = await dados.Servico.RecuperarAsync(
                dados.Dono.Id, primeiro.IdSincronizacao, default);
            Assert.NotNull(antes);
            await RegistrarOficialAsync(dados, saldoEsperado: 1);
            var depois = await dados.Servico.RecuperarAsync(
                dados.Dono.Id, primeiro.IdSincronizacao, default);
            Assert.Equal(antes, depois);
            Assert.Equal(0, await SaldoAsync(dados));
            Assert.Equal(2, await dados.Banco.DevolucoesGarrafao.CountAsync());
        });

    [Fact]
    public Task ConsultaListaSomenteEmprestimosAbertos() =>
        ComBancoAsync("Development", async dados =>
        {
            var dto = new ConsultarEmprestimosDevolucaoHttpDto
            {
                Nome = "João Teste", ClienteId = dados.ClienteId,
                ClienteConfirmado = true
            };
            var antes = await dados.Servico.ConsultarEmprestimosAsync(dto, default);
            var emprestimo = Assert.Single(antes.Emprestimos);
            Assert.Equal(2, emprestimo.Saldo);
            Assert.Equal(dados.EmprestimoId, emprestimo.Id);
            await RegistrarOficialAsync(dados, 2);
            var depois = await dados.Servico.ConsultarEmprestimosAsync(dto, default);
            Assert.Empty(depois.Emprestimos);
            Assert.NotNull(depois.Cliente);
            Assert.Null(depois.Erro);
        });

    [Fact]
    public Task SessaoRevogadaDepoisDaRevisaoNaoBaixaEmprestimo() =>
        ComBancoAsync("Development", async dados =>
        {
            var preparada = await dados.Servico.PrepararAsync(Entrada(dados), default);
            Assert.NotNull(preparada.Dados);
            using var store = new DevolucoesHttpAssistenteServico(TimeProvider.System);
            var revisao = store.Criar(dados.Dono.Id, preparada.Dados)!;
            dados.Contexto.User = new ClaimsPrincipal(new ClaimsIdentity());
            var resultado = await dados.Servico.RegistrarAsync(revisao, default);
            Assert.Null(resultado.Devolucao);
            Assert.NotNull(resultado.Erro);
            Assert.Equal(0, await dados.Banco.DevolucoesGarrafao.CountAsync());
            Assert.Equal(2, await SaldoAsync(dados));
        });

    [Fact]
    public Task ModeloMantemControleDeConcorrenciaEChaveUnica() =>
        ComBancoAsync("Development", async dados =>
        {
            var emprestimo = dados.Banco.Model.FindEntityType(typeof(EmprestimoGarrafao))!;
            Assert.True(emprestimo.FindProperty(nameof(EmprestimoGarrafao.Saldo))!.IsConcurrencyToken);
            var devolucao = dados.Banco.Model.FindEntityType(typeof(DevolucaoGarrafao))!;
            Assert.Contains(devolucao.GetIndexes(), i => i.IsUnique &&
                i.Properties.Count == 1 &&
                i.Properties[0].Name == nameof(DevolucaoGarrafao.IdSincronizacao));
            Assert.Equal(2, await SaldoAsync(dados));
        });
}
