using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.Servicos;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.DataProtection;
using System.Net;
using SimonAguas.API.Servicos.Assistente;
using SimonAguas.API.DTOs.Assistente;

var builder = WebApplication.CreateBuilder(args);
var autorizados = new UsuariosAutorizados(builder.Configuration["Acesso:UsuariosAutorizados"],
    builder.Environment.IsDevelopment());
builder.Services.AddSingleton(autorizados);

var diretorioChaves = builder.Configuration["Seguranca:DiretorioChaves"];
if (!string.IsNullOrWhiteSpace(diretorioChaves))
{
    if (!Path.IsPathFullyQualified(diretorioChaves))
        throw new InvalidOperationException("Informe um diretório absoluto e privado para as chaves.");
    builder.Services.AddDataProtection()
        .SetApplicationName("SimonAguasPortfolio")
        .PersistKeysToFileSystem(new DirectoryInfo(diretorioChaves));
}

// Porta fornecida pelo Railway em produção.
var porta = Environment.GetEnvironmentVariable("PORT");

if (builder.Environment.IsProduction() &&
    !string.IsNullOrWhiteSpace(porta))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{porta}");
}

// Conexão com o banco de dados
var conexao = builder.Configuration
    .GetConnectionString("ConexaoPadrao")
    ?? throw new InvalidOperationException(
        "Conexão não configurada.");

BancoPortfolio.Validar(conexao);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ResponsavelInterceptor>();
builder.Services.AddDbContext<SimonAguasContexto>((servicos, options) =>
    options.UseMySQL(conexao)
        .AddInterceptors(servicos.GetRequiredService<ResponsavelInterceptor>()));

// Permite senhas mais curtas somente no ambiente de desenvolvimento.
var tamanhoMinimoSenha = builder.Environment.IsDevelopment() ? 8 : 15;

// Configuração do Identity
builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    // Requisitos de senha
    options.Password.RequiredLength = tamanhoMinimoSenha;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = false;

    // Bloqueio por tentativas incorretas
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan =
        TimeSpan.FromMinutes(15);

    options.Lockout.AllowedForNewUsers = true;

    options.User.RequireUniqueEmail = false;
})
.AddEntityFrameworkStores<SimonAguasContexto>()
.AddDefaultTokenProviders();

// Configuração dos cookies
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "__Host-SimonAguasPortfolio.Auth";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;

    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;

    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;

    // Confere o selo de segurança sem estender a validade de 8 horas.
    // A troca de senha pelo Identity muda esse selo no banco.
    options.Events.OnValidatePrincipal = async contexto =>
    {
        var acesso = contexto.HttpContext.RequestServices
            .GetRequiredService<SignInManager<IdentityUser>>();

        if (contexto.Principal is null ||
            !autorizados.Permitido(contexto.Principal.Identity?.Name) ||
            await acesso.ValidateSecurityStampAsync(contexto.Principal) is null)
        {
            contexto.RejectPrincipal();
            await acesso.SignOutAsync();
        }
    };
});

builder.Services.AddAuthorization();

// Controllers e documentação
builder.Services.AddControllersWithViews(o =>
    o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = "X-CSRF-TOKEN";
    o.Cookie.Name = "__Host-SimonAguasPortfolio.Csrf";
    o.Cookie.Path = "/";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});

builder.Services.AdicionarLimitesHttpSimon();

builder.Services.AddOpenApi();

// Serviços
builder.Services.AddScoped<VendaServico>();
builder.Services.AddScoped<ClienteCadastroServico>();
builder.Services.AddScoped<EmprestimoServico>();
builder.Services.AddScoped<ContaReceberServico>();
builder.Services.AddScoped<EstoqueServico>();
builder.Services.AddScoped<DespesaServico>();
builder.Services.AddScoped<RelatorioServico>();
builder.Services.AddScoped<InterpretacaoPedidoServico>();
builder.Services.AddScoped<ValidadorPedidoServico>();
builder.Services.AddScoped<ConsultaClienteAssistenteServico>();
builder.Services.AddScoped<CadastroClienteAssistenteServico>();
builder.Services.AddScoped<RegistroClienteAssistenteServico>();
builder.Services.AddScoped<PreparacaoItensAssistenteServico>();
builder.Services.AddScoped<MontagemRascunhoVendaServico>();
builder.Services.AddScoped<PreparacaoRegistroVendaAssistenteServico>();
builder.Services.AddScoped<OperacoesPendentesAssistenteServico>();
builder.Services.AddScoped<RegistroVendaAssistenteServico>();
builder.Services.AddScoped<RecuperacaoVendaAssistenteServico>();
builder.Services.AddScoped<IQuitacaoAssistenteServico, QuitacaoAssistenteServico>();
builder.Services.AddScoped<IDevolucaoAssistenteServico, DevolucaoAssistenteServico>();
builder.Services.AddSingleton<TimeProvider>(
    TimeProvider.System);

builder.Services.AddSingleton<ControladorConsumoGemini>();
builder.Services.AddSingleton<PreviaHttpAssistenteServico>();
builder.Services.AddSingleton<QuitacoesHttpAssistenteServico>();
builder.Services.AddSingleton<DevolucoesHttpAssistenteServico>();
builder.Services.AddSingleton<IExtracaoOcrAssistente, ExtracaoOcrHttpAssistente>();

// Configuração do Assistente Simon
builder.Services.Configure<ConfiguracaoAcessoAssistente>(
    builder.Configuration.GetSection(ConfiguracaoAcessoAssistente.Secao));

builder.Services.Configure<ConfiguracaoGemini>(
    builder.Configuration.GetSection(
        ConfiguracaoGemini.Secao));

builder.Services.AddHttpClient<
    IServicoInteligenciaArtificial,
    ServicoGemini>((servicos, cliente) =>
{
    var configuracao = servicos
        .GetRequiredService<
            Microsoft.Extensions.Options.IOptions<ConfiguracaoGemini>>()
        .Value;

    cliente.BaseAddress = new Uri(
        "https://generativelanguage.googleapis.com/");

    cliente.Timeout = TimeSpan.FromSeconds(
        configuracao.TempoLimiteSegundos);
})
.RedactLoggedHeaders(new[] { "x-goog-api-key" });

// A confiança precisa ser uma decisão explícita do operador.
var railway = builder.Environment.IsProduction() &&
    !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RAILWAY_SERVICE_ID"));
var modoProxy = builder.Configuration["Proxy:Modo"];
var usarProxy = builder.Environment.IsProduction() &&
    modoProxy is "RailwayEdge" or "RedesConfiaveis";
if (usarProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardedForHeaderName = "X-Real-IP";
        options.ForwardLimit = 1;
        options.RequireHeaderSymmetry = true;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        if (modoProxy == "RailwayEdge")
        {
            // Railway não publica CIDRs fixos dos proxies. Este modo só é
            // adequado em ambiente isolado, sem serviços não confiáveis ou TCP público.
            if (!railway) throw new InvalidOperationException("Modo de proxy incompatível.");
        }
        else
        {
            var redes = (builder.Configuration["Proxy:Redes"] ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (redes.Length == 0) throw new InvalidOperationException("Configure os proxies confiáveis.");
            foreach (var rede in redes)
            {
                if (IPAddress.TryParse(rede, out var ip))
                    options.KnownProxies.Add(ip);
                else if (System.Net.IPNetwork.TryParse(rede, out var cidr) && cidr.PrefixLength > 0)
                    options.KnownIPNetworks.Add(cidr);
                else throw new InvalidOperationException("Rede de proxy inválida.");
            }
        }
    });
}

// Nunca usar Development na hospedagem para liberar o assistente.
if (builder.Environment.IsProduction() &&
    builder.Configuration.GetValue<bool>("Assistente:HabilitadoEmProducao"))
{
    var gemini = builder.Configuration.GetSection(ConfiguracaoGemini.Secao)
        .Get<ConfiguracaoGemini>() ?? new ConfiguracaoGemini();
    if (string.IsNullOrWhiteSpace(gemini.ApiKey) || string.IsNullOrWhiteSpace(gemini.Modelo))
        throw new InvalidOperationException(
            "Assistente habilitado em produção sem configuração do Gemini. Confira as variáveis do servidor.");
}

var app = builder.Build();



// OCR local: somente a prévia comercial reconstruída pode ser enviada,
// após autorização expressa. Não registra clientes, vendas ou pagamentos.
if (app.Environment.IsDevelopment() &&
    args.Length == 1 &&
    args[0] == "testar-assistente-ocr")
{
    await using var escopo = app.Services.CreateAsyncScope();
    var interpretador = escopo.ServiceProvider
        .GetRequiredService<InterpretacaoPedidoServico>();
    await new OcrAssistenteConsole(interpretador).ExecutarAsync();
    return;
}


// Teste local da busca de clientes, sem chamadas ao Gemini.
if (app.Environment.IsDevelopment() &&
    args.Length == 1 &&
    args[0] == "testar-busca-clientes")
{
    Console.WriteLine("=== SIMON - BUSCA DE CLIENTES ===");
    Console.WriteLine("Somente leitura. Utilize cadastros fictícios do banco local.");
    Console.WriteLine("Não utiliza a API Gemini. Digite 'sair' para encerrar.");

    while (true)
    {
        Console.WriteLine();
        Console.Write("Nome (opcional): ");
        var nome = Console.ReadLine();
        if (nome is null || nome.Trim().Equals("sair", StringComparison.OrdinalIgnoreCase))
            break;

        Console.Write("Telefone com DDD (opcional): ");
        var telefone = Console.ReadLine();
        if (telefone is null || telefone.Trim().Equals("sair", StringComparison.OrdinalIgnoreCase))
            break;

        try
        {
            await using var escopoConsulta = app.Services.CreateAsyncScope();
            var consulta = escopoConsulta.ServiceProvider
                .GetRequiredService<ConsultaClienteAssistenteServico>();
            var resultado = await consulta.BuscarAsync(nome, telefone);
            ExibirBuscaCliente(resultado);
            var confirmado = await ConfirmarClienteNoConsoleAsync(
                app.Services, resultado, incluirEndereco: true);
            if (confirmado is not null)
                ExibirEnderecoCadastrado(confirmado);
        }
        catch (Exception)
        {
            Console.WriteLine("Não foi possível consultar os cadastros. Verifique o banco local.");
        }
    }

    return;
}

// Teste isolado do cadastro assistido, sem consumo do Gemini.
if (app.Environment.IsDevelopment() &&
    args.Length == 1 &&
    args[0] == "testar-cadastro-clientes")
{
    Console.WriteLine("Somente dados fictícios. Nenhum cadastro será gravado.");
    await CadastroClienteAssistenteConsole.ExecutarAsync(app.Services,
        new RascunhoClienteAssistenteDto(null, null, null, null, null));
    return;
}

// A gravação real é ativada por um comando separado, apenas no ambiente
// local conhecido. O modo testar-assistente continua sem cadastros.
var testarCadastroReal = args.Length == 1 && args[0] == "testar-assistente-cadastro";
var testarOcrVendaReal = args.Length == 1 && args[0] == "testar-assistente-ocr-venda";
var testarVendaReal = testarOcrVendaReal ||
    (args.Length == 1 && args[0] == "testar-assistente-venda");
if (testarCadastroReal || testarVendaReal)
{
    var localPermitido = false;
    try
    {
        var configuracaoLocal = new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(conexao);
        localPermitido = app.Environment.IsDevelopment() &&
            (string.Equals(configuracaoLocal.Server, "localhost", StringComparison.OrdinalIgnoreCase) ||
             configuracaoLocal.Server == "127.0.0.1") &&
            configuracaoLocal.Port == 3306 &&
            configuracaoLocal.Database == "simon_aguas_portfolio";
    }
    catch (ArgumentException) { }

    if (!localPermitido)
    {
        Console.WriteLine("Gravação bloqueada: utilize Development e o MySQL local simon_aguas_portfolio na porta 3306.");
        Environment.ExitCode = 1;
        return;
    }
}

// Teste local da integração com o Gemini.
if (app.Environment.IsDevelopment() &&
    args.Length == 1 &&
    (args[0] == "testar-assistente" || testarCadastroReal || testarVendaReal))
{
    await using var escopo = app.Services.CreateAsyncScope();

    var assistente = escopo.ServiceProvider
        .GetRequiredService<InterpretacaoPedidoServico>();

    Console.WriteLine();
    Console.WriteLine("========================================");
    Console.WriteLine("         ASSISTENTE SIMON - BETA");
    Console.WriteLine("========================================");
    Console.WriteLine(testarOcrVendaReal
        ? "Modo OCR local: somente novos pedidos; cadastro e venda exigem suas confirmações."
        : testarVendaReal
        ? "Modo local: clientes, vendas, pagamentos e devoluções exigem suas confirmações."
        : testarCadastroReal
        ? "Modo local: permite gravar clientes mediante confirmação CADASTRAR. Vendas continuam em prévia."
        : "Modo de testes local.");
    Console.WriteLine("Utilize somente dados fictícios.");
    Console.WriteLine("Digite 'sair' para encerrar.");

    var acessoLocal = app.Services.GetRequiredService<IHttpContextAccessor>();
    var contextoAnterior = acessoLocal.HttpContext;
    try
    {
        if (testarVendaReal)
        {
            // Contexto local apenas para o Identity. O principal é criado pelo
            // Identity somente depois de verificar a senha real da conta.
            var contextoLocal = new DefaultHttpContext { RequestServices = escopo.ServiceProvider };
            acessoLocal.HttpContext = contextoLocal;
            var principal = await SessaoVendaAssistenteConsole.AutenticarAsync(escopo.ServiceProvider);
            if (principal is null)
            {
                Environment.ExitCode = 1;
                return;
            }
            contextoLocal.User = principal;
            Console.WriteLine($"Responsável autenticado: {principal.Identity?.Name}");
        }

    var ocrVenda = testarOcrVendaReal ? new OcrAssistenteConsole(assistente) : null;

    while (true)
    {
        string? mensagem = null;
        if (ocrVenda is null)
        {
            Console.WriteLine();
            Console.WriteLine("Digite a mensagem do cliente:");
            Console.Write("> ");

            mensagem = Console.ReadLine();
            if (mensagem is null ||
                mensagem.Trim().Equals("sair", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Encerrando o assistente.");
                break;
            }
            if (string.IsNullOrWhiteSpace(mensagem))
                continue;
        }

        try
        {
            var cronometro = System.Diagnostics.Stopwatch.StartNew();
            InterpretacaoPedidoDto pedido;
            if (ocrVenda is not null)
            {
                // O OCR já fez a interpretação e restaurou os dados locais.
                // Nunca enviar esse DTO ou os complementos cadastrais à IA.
                var interpretado = await ocrVenda.LerPedidoAsync(encaminharParaVenda: true);
                if (interpretado is null)
                {
                    Console.WriteLine("Encerrando o assistente.");
                    break;
                }
                if (interpretado.Intencao != "registrar_venda" ||
                    interpretado.PossuiAmbiguidade || interpretado.Alternativas.Count != 0)
                {
                    Console.WriteLine("OCR: somente novas vendas sem ambiguidades podem avançar.");
                    continue;
                }
                pedido = interpretado;
                cronometro.Restart(); // não incluir tempo de revisão manual do OCR
            }
            else
            {
                Console.WriteLine();
                Console.WriteLine("Interpretando mensagem...");
                pedido = await assistente.InterpretarAsync(mensagem!);

                // A memória só se aplica ao modo de texto. Dados restaurados
                // pelo OCR não entram na conversa enviada ao Gemini.
                if (pedido.Intencao == "registrar_venda")
                {
                    var conversa = await ConversaPedidoAssistenteConsole.ExecutarAsync(assistente, mensagem!, pedido);
                    if (conversa.Encerrar) break;
                    if (conversa.Pedido is null) continue;
                    pedido = conversa.Pedido;
                }
            }

            ResultadoBuscaClienteDto? buscaCliente = null;
            var falhaBuscaCliente = false;

            // Somente intenções comerciais reconhecidas podem consultar cadastros.
            // Os dados obtidos do MySQL não são reenviados ao Gemini.
            if (pedido.Intencao is "registrar_venda" or "alterar_pedido"
                or "cancelar_pedido" or "informar_pagamento" or "consultar_dividas"
                or "consultar_garrafoes" or "devolver_garrafao")
            {
                try
                {
                    await using var escopoConsulta = app.Services.CreateAsyncScope();
                    var consulta = escopoConsulta.ServiceProvider
                        .GetRequiredService<ConsultaClienteAssistenteServico>();
                    buscaCliente = await consulta.BuscarAsync(pedido);
                }
                catch (Exception)
                {
                    // Não descarta uma interpretação já obtida nem inventa um cliente.
                    falhaBuscaCliente = true;
                }
            }

            cronometro.Stop();

            Console.WriteLine();
            Console.WriteLine("========== INTERPRETAÇÃO ==========");

            Console.WriteLine(
                $"Intenção: {pedido.Intencao}");

            Console.WriteLine();
            Console.WriteLine("--- CLIENTE ---");

            Console.WriteLine(
                $"Nome: {pedido.Cliente ?? "Não informado"}");

            Console.WriteLine(
                $"Telefone: {pedido.Telefone ?? "Não informado"}");

            Console.WriteLine(
                $"Endereço: {pedido.Endereco ?? "Não informado"}");

            if (buscaCliente is not null)
            {
                ExibirBuscaCliente(buscaCliente);
            }
            else
            {
                Console.WriteLine();
                Console.WriteLine("--- BUSCA NO CADASTRO ---");
                Console.WriteLine(falhaBuscaCliente
                    ? "Não foi possível consultar os cadastros. Confirme os dados manualmente."
                    : "Busca não realizada: intenção não reconhecida para consulta.");
            }

            Console.WriteLine();
            Console.WriteLine("--- ENTREGA ---");

            Console.WriteLine(
                $"Modalidade: {pedido.ModalidadeRecebimento ?? "Não informada"}");

            Console.WriteLine(
                $"Usar endereço cadastrado: {(pedido.UsarEnderecoCadastrado ? "Sim" : "Não")}");

            Console.WriteLine(
                $"Previsão de entrega: {pedido.PrevisaoEntrega ?? "Não informada"}");

            Console.WriteLine();
            Console.WriteLine("--- PRODUTOS ---");

            if (pedido.Itens.Count == 0)
            {
                Console.WriteLine(
                    "Nenhum produto definido.");
            }

            foreach (var item in pedido.Itens)
            {
                if (item is null)
                {
                    Console.WriteLine("- Item inválido.");
                    continue;
                }

                Console.WriteLine(
                    $"- Produto: {item.Produto ?? "Não identificado"}");

                Console.WriteLine(
                    $"  Quantidade: {item.Quantidade?.ToString() ?? "Não informada"}");

                Console.WriteLine(
                    $"  Tipo: {item.TipoVenda ?? "Não informado"}");

                Console.WriteLine(
                    $"  Preço de referência: {item.PrecoReferenciado?.ToString("C2") ?? "Não informado"}");

                if (!string.IsNullOrWhiteSpace(item.Observacoes))
                {
                    Console.WriteLine(
                        $"  Observações: {item.Observacoes}");
                }
            }

            Console.WriteLine();
            Console.WriteLine("--- PAGAMENTO ---");

            Console.WriteLine(
                $"Forma: {pedido.FormaPagamento ?? "Não informada"}");

            Console.WriteLine(
                $"Situação: {pedido.SituacaoPagamento}");

            Console.WriteLine(
                $"Previsão: {pedido.PrevisaoPagamento ?? "Não informada"}");
            if (pedido.Intencao == "informar_pagamento")
            {
                Console.WriteLine($"Valor declarado: {pedido.ValorPagamentoInformado?.ToString("C2") ?? "Não informado"}");
                Console.WriteLine($"Pagamento parcial mencionado: {(pedido.PagamentoParcialInformado ? "Sim" : "Não")}");
            }
            if (pedido.Intencao == "devolver_garrafao")
            {
                Console.WriteLine($"Marca declarada: {TextoConsole(pedido.MarcaDevolucao)}");
                Console.WriteLine($"Quantidade declarada: {pedido.QuantidadeDevolucao?.ToString() ?? "Não informada"}");
                Console.WriteLine($"Situação da devolução: {pedido.SituacaoDevolucao}");
            }

            Console.WriteLine();
            Console.WriteLine("--- HISTÓRICO ---");

            Console.WriteLine(
                $"Consultar histórico: {(pedido.ConsultarHistorico ? "Sim" : "Não")}");

            Console.WriteLine(
                $"Referência anterior: {pedido.ReferenciaPedidoAnterior ?? "Nenhuma"}");

            Console.WriteLine();
            Console.WriteLine("--- AMBIGUIDADES ---");

            Console.WriteLine(
                $"Possui ambiguidade: {(pedido.PossuiAmbiguidade ? "Sim" : "Não")}");

            for (int i = 0; i < pedido.Alternativas.Count; i++)
            {
                var alternativa = pedido.Alternativas[i];

                if (alternativa is null)
                {
                    continue;
                }

                Console.WriteLine();
                Console.WriteLine($"Alternativa {i + 1}:");

                Console.WriteLine(
                    alternativa.Descricao ?? "Sem descrição");

                foreach (var item in alternativa.Itens)
                {
                    if (item is null)
                    {
                        continue;
                    }

                    Console.WriteLine(
                        $"  - {item.Quantidade?.ToString() ?? "?"} x {item.Produto ?? "Produto desconhecido"}");
                }

                Console.WriteLine(
                    $"  Pagamento: {alternativa.FormaPagamento ?? "Não informado"}");

                Console.WriteLine(
                    $"  Modalidade: {alternativa.ModalidadeRecebimento ?? "Não informada"}");

                Console.WriteLine(
                    $"  Endereço: {alternativa.Endereco ?? "Não informado"}");

                Console.WriteLine(
                    $"  Observações: {alternativa.Observacoes ?? "Nenhuma"}");
            }

            Console.WriteLine();
            Console.WriteLine("--- PERGUNTAS ---");

            if (pedido.PerguntasEsclarecimento.Count == 0)
            {
                Console.WriteLine("Nenhuma pergunta gerada.");
            }

            foreach (var pergunta in pedido.PerguntasEsclarecimento)
            {
                Console.WriteLine($"- {pergunta}");
            }

            Console.WriteLine();
            Console.WriteLine("--- PENDÊNCIAS DA INTERPRETAÇÃO INICIAL ---");

            if (pedido.InformacoesFaltantes.Count == 0)
            {
                Console.WriteLine(
                    "Nenhuma pendência de interpretação identificada nesta etapa.");
            }

            foreach (var pendencia in pedido.InformacoesFaltantes)
            {
                Console.WriteLine($"- {pendencia}");
            }

            Console.WriteLine();
            Console.WriteLine("--- OBSERVAÇÕES ---");

            Console.WriteLine(
                pedido.Observacoes ?? "Nenhuma.");

            // O funcionário decide após ler a interpretação inteira.
            // A escolha fica somente nesta execução; não muda o pedido original.
            ClienteConfirmadoDto? clienteConfirmado = null;
            string? nomeManualCadastro = null;
            string? telefoneManualCadastro = null;
            if (buscaCliente is not null)
            {
                var precisaEndereco = pedido.Intencao == "registrar_venda" ||
                    pedido.ModalidadeRecebimento == "entrega" ||
                    (pedido.UsarEnderecoCadastrado && pedido.ModalidadeRecebimento != "retirada");
                clienteConfirmado = await ConfirmarClienteNoConsoleAsync(
                    app.Services, buscaCliente, precisaEndereco);

                if (clienteConfirmado is not null && precisaEndereco)
                    ExibirEnderecoCadastrado(clienteConfirmado);
            }

            // Mensagem copiada sem nome/telefone: permita identificação manual,
            // apenas pelo cadastro local, sem nova chamada ao Gemini.
            if ((pedido.Intencao == "registrar_venda" ||
                RegrasOperacoesPendentesAssistente.IntencaoSuportada(pedido.Intencao)) &&
                clienteConfirmado is null)
            {
                Console.Write("Nome do cliente para buscar manualmente (Enter para pular): ");
                var nomeManual = Console.ReadLine();
                Console.Write("Telefone com DDD (Enter para pular): ");
                var telefoneManual = Console.ReadLine();
                nomeManualCadastro = nomeManual;
                telefoneManualCadastro = telefoneManual;
                if (!string.IsNullOrWhiteSpace(nomeManual) || !string.IsNullOrWhiteSpace(telefoneManual))
                {
                    await using var escopoManual = app.Services.CreateAsyncScope();
                    var consulta = escopoManual.ServiceProvider.GetRequiredService<ConsultaClienteAssistenteServico>();
                    var buscaManual = await consulta.BuscarAsync(nomeManual, telefoneManual);
                    ExibirBuscaCliente(buscaManual);
                    clienteConfirmado = await ConfirmarClienteNoConsoleAsync(app.Services, buscaManual,
                        pedido.Intencao == "registrar_venda");
                }
            }

            if (pedido.Intencao == "registrar_venda" && clienteConfirmado is null &&
                !pedido.PossuiAmbiguidade && (pedido.Alternativas?.Count ?? 0) == 0)
            {
                Console.Write("Deseja revisar um novo cadastro ou conferir possíveis duplicidades? (s/N): ");
                if (Console.ReadLine()?.Trim().Equals("s", StringComparison.OrdinalIgnoreCase) == true)
                {
                    var dadosCadastro = CadastroClienteAssistenteServico.Criar(
                        pedido, nomeManualCadastro, telefoneManualCadastro);
                    clienteConfirmado = await CadastroClienteAssistenteConsole.ExecutarAsync(
                        app.Services, dadosCadastro, permitirGravar: testarCadastroReal || testarVendaReal);
                    if (clienteConfirmado is not null)
                        ExibirEnderecoCadastrado(clienteConfirmado);
                }
            }

            if (pedido.Intencao == "registrar_venda")
            {
                Console.WriteLine();
                Console.WriteLine("--- CATÁLOGO E HISTÓRICO ---");
                try
                {
                    await using var escopoPrevia = app.Services.CreateAsyncScope();
                    var preparacao = escopoPrevia.ServiceProvider
                        .GetRequiredService<PreparacaoItensAssistenteServico>();
                    var previa = await preparacao.PrepararAsync(pedido, clienteConfirmado);
                    ExibirPreviaItens(previa);

                    var escolhas = EscolherProdutosNaPrevia(previa);
                    if (escolhas.Count > 0)
                    {
                        // Novo escopo para reler catálogo e preços após a escolha.
                        await using var escopoRecalculo = app.Services.CreateAsyncScope();
                        var recalculo = escopoRecalculo.ServiceProvider
                            .GetRequiredService<PreparacaoItensAssistenteServico>();
                        var revisada = await recalculo.PrepararAsync(
                            pedido, clienteConfirmado, produtosEscolhidos: escolhas);

                        Console.WriteLine();
                        Console.WriteLine("--- PRÉVIA REVISADA ---");
                        ExibirPreviaItens(revisada);
                        previa = revisada;
                    }

                    if (testarOcrVendaReal && !string.IsNullOrWhiteSpace(pedido.Observacoes))
                    {
                        Console.WriteLine($"Referência do OCR: {TextoConsole(pedido.Observacoes)}");
                        Console.WriteLine("Promessas não comprovam devolução. Informe apenas os vazios realmente recebidos.");
                    }

                    if (!await RascunhoVendaConsole.ExecutarAsync(
                        app.Services, pedido, clienteConfirmado, previa, testarVendaReal))
                        break; // Resultado incerto: encerrar, não gerar outro identificador.
                }
                catch (Exception)
                {
                    Console.WriteLine("Não foi possível concluir a consulta ou revisão. Confira qualquer resultado já exibido.");
                }
            }

            if (RegrasOperacoesPendentesAssistente.IntencaoSuportada(pedido.Intencao))
            {
                if (!await OperacoesPendentesAssistenteConsole.ExecutarAsync(
                    app.Services, pedido, clienteConfirmado, testarVendaReal))
                    break;
            }

            Console.WriteLine();
            Console.WriteLine(testarOcrVendaReal
                ? $"Tempo de busca inicial após OCR: {cronometro.Elapsed.TotalSeconds:F2} segundos"
                : $"Tempo de interpretação e busca inicial: {cronometro.Elapsed.TotalSeconds:F2} segundos");

            if (testarVendaReal)
                Console.WriteLine("Confira acima o resultado da confirmação. Apenas operações expressamente confirmadas podem ter sido gravadas.");
            else if (testarCadastroReal)
                Console.WriteLine("Nenhuma venda ou pagamento foi gravado. O cadastro confirmado e a cota do Gemini podem ter sido atualizados.");
            else
                Console.WriteLine("Nenhum vínculo de cliente nem operação comercial foi gravado no banco. Somente a cota do Gemini pode ter sido atualizada.");

            Console.WriteLine("====================================");
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine();
            Console.WriteLine(testarOcrVendaReal
                ? "Falha na comunicação. Confira qualquer operação já confirmada antes de repetir."
                : $"Falha na comunicação com a IA: {ex.Message}");

            if (!testarOcrVendaReal)
                Console.WriteLine("Você pode tentar novamente.");
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine(
                "A requisição foi cancelada ou excedeu o tempo limite.");
        }
        catch (Exception ex)
        {
            Console.WriteLine();
            Console.WriteLine(testarOcrVendaReal
                ? "Erro durante a revisão. Confira qualquer operação já confirmada antes de repetir."
                : $"Erro na interpretação: {ex.Message}");
        }
    }

    }
    finally
    {
        acessoLocal.HttpContext = contextoAnterior;
    }

    return;
}


// Aplica as migrations do banco de dados manualmente.
if (args.Length == 1 && args[0] == "migrar-banco")
{
    await using var escopo = app.Services.CreateAsyncScope();

    var banco = escopo.ServiceProvider
        .GetRequiredService<SimonAguasContexto>();

    Console.WriteLine("Aplicando migrations...");

    await banco.Database.MigrateAsync();

    Console.WriteLine("Banco atualizado com sucesso.");

    return;
}

// Dados sintéticos: somente em Development, no banco isolado do portfólio.
if (args.Length == 1 && args[0] == "popular-demo")
{
    if (!app.Environment.IsDevelopment())
        throw new InvalidOperationException("A carga de demonstração exige Development.");
    await using var escopo = app.Services.CreateAsyncScope();
    var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
    var criado = await DadosDemonstracao.CriarAsync(banco);
    Console.WriteLine(criado ? "Dados fictícios criados." : "Banco já contém dados; nenhuma alteração realizada.");
    return;
}

// Os comandos administrativos encerram o processo antes de iniciar o servidor.
if (args.Length > 0 &&
    (args[0] == "criar-usuario" || args[0] == "recuperar-senha"))
{
    if (args.Length != 2 || !autorizados.Permitido(args[1]))
    {
        Console.Error.WriteLine(
            "Informe uma conta autorizada após o comando. Digite a senha no terminal.");

        Environment.ExitCode = 1;
        return;
    }

    await using var escopo = app.Services.CreateAsyncScope();

    var usuarios = escopo.ServiceProvider
        .GetRequiredService<UserManager<IdentityUser>>();

    var banco = escopo.ServiceProvider
        .GetRequiredService<SimonAguasContexto>();

    await UsuarioInicial.ExecutarAsync(
        usuarios,
        banco,
        args[1].Trim().ToLowerInvariant(),
        args[0] == "recuperar-senha",
        app.Environment.EnvironmentName, autorizados);

    return;
}

if (!app.Environment.IsDevelopment() && !autorizados.TemContas)
    throw new InvalidOperationException("Configure a lista privada de usuários autorizados.");
if (railway && !usarProxy)
    throw new InvalidOperationException("Configure explicitamente o modo do proxy Railway.");
if (usarProxy)
    app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().RequireAuthorization();
}
else
{
    app.UseExceptionHandler(erro => erro.Run(async contexto =>
    {
        contexto.Response.StatusCode = 500;

        await contexto.Response.WriteAsJsonAsync(new
        {
            mensagem = "Erro interno."
        });
    }));

    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.Use(async (contexto, proximo) =>
{
    if (!contexto.Request.IsHttps)
    {
        contexto.Response.StatusCode = 400;
        return;
    }

    var headers = contexto.Response.Headers;

    headers["Cache-Control"] = "no-store";
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "no-referrer";

    headers["Content-Security-Policy"] =
        "default-src 'self'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'; form-action 'self'";

    await proximo();
});

// Disponibiliza somente os arquivos públicos da interface.
if (app.Environment.IsDevelopment())
{
    // Frontend utilizado durante o desenvolvimento local.
    var pastaPublica = Path.GetFullPath(Path.Combine(
        app.Environment.ContentRootPath,
        "..", "..", "frontend", "public"));

    if (Directory.Exists(pastaPublica))
    {
        var arquivos =
            new Microsoft.Extensions.FileProviders.PhysicalFileProvider(
                pastaPublica);

        app.Lifetime.ApplicationStopped.Register(arquivos.Dispose);

        app.UseDefaultFiles(new DefaultFilesOptions
        {
            FileProvider = arquivos
        });

        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = arquivos
        });
    }
}
else
{
    // Frontend publicado no wwwroot pelo Dockerfile.
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.UseRateLimiter();

app.UseAuthentication();

// Uma sessão temporária só permite consultar a sessão, renovar o token,
// trocar a senha ou sair. Também protege novas rotas adicionadas no futuro.
app.Use(async (contexto, proximo) =>
{
    if (contexto.User.HasClaim(UsuarioInicial.Troca, "1") &&
        contexto.GetEndpoint()?.Metadata
            .GetMetadata<PermitirSenhaTemporariaAttribute>() is null)
    {
        contexto.Response.StatusCode = StatusCodes.Status403Forbidden;

        await contexto.Response.WriteAsJsonAsync(new
        {
            codigo = "troca_senha_obrigatoria"
        });

        return;
    }

    await proximo();
});

app.UseAuthorization();

// Exige autenticação nos controllers
app.MapControllers().RequireAuthorization();

app.Run();

// Apresenta sugestões; não altera o pedido, não seleciona nem cadastra clientes.
static void ExibirBuscaCliente(ResultadoBuscaClienteDto resultado)
{
    Console.WriteLine();
    Console.WriteLine("--- BUSCA NO CADASTRO ---");
    Console.WriteLine($"Situação: {resultado.Situacao}");
    Console.WriteLine(resultado.Mensagem);

    foreach (var candidato in resultado.Candidatos)
    {
        // Impede caracteres de controle do cadastro de interferir no terminal.
        var nomeSeguro = new string(candidato.Nome
            .Where(c => !char.IsControl(c)).ToArray());
        Console.WriteLine($"- {nomeSeguro} (ID {candidato.Id})");
        Console.WriteLine($"  Telefone: {candidato.TelefoneMascarado ?? "Não informado"}");
        Console.WriteLine($"  Correspondência: {candidato.Correspondencia}");
        Console.WriteLine($"  Cadastro: {(candidato.Ativo ? "Ativo" : "Inativo")}");
    }

    if (resultado.TotalCandidatos > resultado.Candidatos.Count)
    {
        Console.WriteLine(
            $"Exibindo {resultado.Candidatos.Count} de {resultado.TotalCandidatos} candidatos. Refine a busca.");
    }

    Console.WriteLine("Nenhum cliente foi selecionado automaticamente.");
}


// Somente o ID digitado pelo operador é aceito. Uma sugestão da IA nunca
// é considerada uma confirmação, mesmo que haja somente um candidato.
static async Task<ClienteConfirmadoDto?> ConfirmarClienteNoConsoleAsync(
    IServiceProvider servicos, ResultadoBuscaClienteDto busca, bool incluirEndereco)
{
    if (busca.Situacao is not ("candidato_unico" or "ambiguo") ||
        !busca.Candidatos.Any(c => c.Ativo))
        return null;

    Console.WriteLine();
    Console.Write("Digite o ID do cliente correto ou Enter para deixar pendente: ");
    var escolha = Console.ReadLine()?.Trim();

    if (string.IsNullOrEmpty(escolha))
    {
        Console.WriteLine("Identificação pendente.");
        return null;
    }
    if (!int.TryParse(escolha, out var id))
    {
        Console.WriteLine("ID inválido. Identificação pendente.");
        return null;
    }

    try
    {
        await using var escopo = servicos.CreateAsyncScope();
        var consulta = escopo.ServiceProvider.GetRequiredService<ConsultaClienteAssistenteServico>();
        var resultado = await consulta.ConfirmarAsync(busca, id, incluirEndereco);
        Console.WriteLine(resultado.Mensagem);
        if (resultado.Cliente is { } cliente)
            Console.WriteLine($"Cliente confirmado nesta prévia: {TextoConsole(cliente.Nome)} (ID {cliente.Id})");
        return resultado.Cliente;
    }
    catch (Exception)
    {
        Console.WriteLine("Não foi possível revalidar o cliente. Identificação pendente.");
        return null;
    }
}

static void ExibirEnderecoCadastrado(ClienteConfirmadoDto cliente)
{
    Console.WriteLine();
    Console.WriteLine("--- ENDEREÇO CADASTRADO ---");
    Console.WriteLine(TextoConsole(cliente.Endereco));
    Console.WriteLine($"Referência: {TextoConsole(cliente.PontoReferencia)}");
}

static string TextoConsole(string? valor) =>
    string.IsNullOrWhiteSpace(valor)
        ? "Não informado"
        : new string(valor.Where(c => !char.IsControl(c)).ToArray());

static void ExibirPreviaItens(PreviaItensAssistenteDto previa)
{
    var cultura = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
    Console.WriteLine($"Compras anteriores analisadas: {previa.VendasHistoricoAnalisadas}");
    foreach (var item in previa.Itens)
    {
        Console.WriteLine($"- Item {item.Posicao}: {TextoConsole(item.Produto ?? item.ProdutoSolicitado)}");
        Console.WriteLine($"  Quantidade: {item.Quantidade?.ToString() ?? "Pendente"}");
        Console.WriteLine($"  Modalidade: {item.Modalidade ?? "Pendente"}");
        if (item.OrigemProduto == "historico" || item.OrigemModalidade == "historico")
            Console.WriteLine("  Sugestão do histórico: precisa de confirmação.");
        Console.WriteLine($"  Preço atual: {item.PrecoUnitario?.ToString("C2", cultura) ?? "Pendente"}");
        Console.WriteLine($"  Subtotal: {item.Subtotal?.ToString("C2", cultura) ?? "Pendente"}");

        if (item.OrigemProduto == "funcionario")
            Console.WriteLine("  Produto escolhido pelo funcionário nesta prévia.");

        if (item.OpcoesProduto.Count > 0)
        {
            Console.WriteLine("  Produtos disponíveis (compras no histórico):");
            foreach (var opcao in item.OpcoesProduto)
                Console.WriteLine($"    ID {opcao.ProdutoId} - {TextoConsole(opcao.Nome)} | {opcao.ComprasComProduto} compra(s) | Modalidade habitual: {opcao.ModalidadeHabitual ?? "Indefinida"}");
            Console.WriteLine("  Uma compra com duas marcas conta para ambas.");
        }
    }

    Console.WriteLine($"Total estimado: {previa.ValorTotalEstimado?.ToString("C2", cultura) ?? "Pendente"}");
    foreach (var pendencia in previa.Pendencias)
        Console.WriteLine($"- {pendencia}");

    Console.WriteLine("Revise os produtos, preços, entrega e pagamento. Nenhuma venda foi registrada.");
}

static Dictionary<int, int> EscolherProdutosNaPrevia(PreviaItensAssistenteDto previa)
{
    var escolhas = new Dictionary<int, int>();
    foreach (var item in previa.Itens.Where(i => i.ProdutoId is null && i.OpcoesProduto.Count > 0))
    {
        Console.Write($"Item {item.Posicao}: digite o ID do produto mostrado acima ou Enter para deixar pendente: ");
        var resposta = Console.ReadLine();
        if (int.TryParse(resposta, out var id) && item.OpcoesProduto.Any(o => o.ProdutoId == id))
            escolhas[item.Posicao] = id;
        else if (!string.IsNullOrWhiteSpace(resposta))
            Console.WriteLine("Opção inválida. O produto permanece pendente.");
    }
    return escolhas;
}
