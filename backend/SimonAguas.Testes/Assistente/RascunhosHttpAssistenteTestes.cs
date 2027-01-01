using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using SimonAguas.API.Controllers;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class RascunhosHttpAssistenteTestes
{
    private const string Dono = "lucas-teste";

    private sealed class Relogio : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Agora;
    }

    private sealed class Ambiente : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "SimonAguas.API";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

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
                ModalidadeRecebimento = "entrega", FormaPagamento = "pix",
                SituacaoPagamento = "prometido", PrevisaoPagamento = "amanhã"
            }));
        }
    }

    [Fact]
    public async Task InterpretacaoAutorizadaGeraIdentificadorVinculadoAoDono()
    {
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var ia = new IaFalsa();
        var c = new AssistenteController(new Ambiente(), store,
            new InterpretacaoPedidoServico(ia, new ValidadorPedidoServico()))
        { ControllerContext = Contexto(Dono) };
        var previa = Json(c.Preparar(new()
        {
            Texto = "Aqui é Luiza Fictícia.\nManda duas Demoágua de troca\nEntrega na Rua das Flores, 85\nAmanhã eu pago no Pix"
        })).GetProperty("previaId").GetGuid();

        Assert.IsType<BadRequestObjectResult>(await c.Interpretar(previa, new(), default));
        var resposta = Json(await c.Interpretar(previa, new() { Autorizado = true }, default));
        var id = resposta.GetProperty("interpretacaoId").GetGuid();
        Assert.Equal(0L, store.Rascunhos.Obter(Dono, id)!.Versao);
        Assert.Equal("Luiza Fictícia", store.Rascunhos.Obter(Dono, id)!.Pedido.Cliente);
        Assert.Null(store.Rascunhos.Obter("outro", id));
        Assert.IsType<NotFoundObjectResult>(await c.Interpretar(previa, new() { Autorizado = true }, default));
        Assert.Equal(1, ia.Chamadas);
    }

    [Fact]
    public void ArmazenaCopiasEProtegePedidoOriginal()
    {
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var pedido = Pedido();
        var s = store.Rascunhos.GuardarInterpretacao(Dono, pedido, 1, 1)!;
        pedido.Itens[0].Quantidade = 999;
        s.Pedido.Itens[0].Quantidade = 888;
        var obtido = store.Rascunhos.Obter(Dono, s.Id)!;
        Assert.Equal(2, obtido.Pedido.Itens[0].Quantidade);
        Assert.Equal(1, obtido.VaziosDeclarados);
        Assert.Equal(ResultadoAlteracaoRascunho.Ok, store.Rascunhos.Atualizar(Dono, s, out var atualizado));
        Assert.Equal(2, atualizado!.Pedido.Itens[0].Quantidade);
    }

    [Fact]
    public void ExpiracaoFixaELimitePorUsuario()
    {
        var relogio = new Relogio();
        using var store = new PreviaHttpAssistenteServico(relogio);
        var sessoes = Enumerable.Range(0, 4).Select(_ =>
            store.Rascunhos.GuardarInterpretacao(Dono, Pedido(), null, null)!).ToArray();
        Assert.Null(store.Rascunhos.GuardarInterpretacao(Dono, Pedido(), null, null));
        Assert.NotNull(store.Rascunhos.GuardarInterpretacao("outro", Pedido(), null, null));
        relogio.Agora += RascunhosHttpAssistenteServico.Validade;
        Assert.All(sessoes, s => Assert.Null(store.Rascunhos.Obter(Dono, s.Id)));
        Assert.NotNull(store.Rascunhos.GuardarInterpretacao(Dono, Pedido(), null, null));
    }

    [Fact]
    public void MudancasConcorrentesAceitamUmaSoVersao()
    {
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var s = store.Rascunhos.GuardarInterpretacao(Dono, Pedido(), null, null)!;
        var resultados = Enumerable.Range(0, 8).AsParallel().Select(indice =>
            store.Rascunhos.Atualizar(Dono, s, out _)).ToArray();
        Assert.Single(resultados, r => r == ResultadoAlteracaoRascunho.Ok);
        Assert.Equal(7, resultados.Count(r => r == ResultadoAlteracaoRascunho.Conflito));
    }

    [Fact]
    public async Task AbreRascunhoSemConfirmarClientePagamentoPrecoEVazios()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var s = Guardar(store);
        var c = Criar(banco, store);
        var json = Json(await c.Abrir(new() { InterpretacaoId = s.Id }, default));
        Assert.Equal(1L, json.GetProperty("versao").GetInt64());
        var estado = store.Rascunhos.Obter(Dono, s.Id)!;
        Assert.Equal("candidato_unico", estado.Busca!.Situacao);
        Assert.Null(estado.Rascunho!.Cliente);
        Assert.Null(estado.Rascunho.Pagamento);
        Assert.Null(estado.Rascunho.VaziosDevolvidos);
        Assert.Null(estado.Rascunho.Itens[0].PrecoConfirmado);
        Assert.False(estado.Rascunho.RecebimentoConfirmado);
        Assert.Equal(12m, json.GetProperty("revisao").GetProperty("Total").GetDecimal());
        Assert.False(json.GetProperty("podeRegistrar").GetBoolean());
        Assert.IsType<ConflictObjectResult>(await c.Abrir(new() { InterpretacaoId = s.Id }, default));
        await SemGravacoes(banco);
    }

    [Fact]
    public async Task OutroUsuarioNaoAbreConsultaEditaBuscaConfirmaOuDescarta()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var s = Guardar(store);
        var outro = Criar(banco, store, "outro");
        Assert.IsType<NotFoundObjectResult>(await outro.Abrir(new() { InterpretacaoId = s.Id }, default));
        var c = Criar(banco, store);
        await c.Abrir(new() { InterpretacaoId = s.Id }, default);
        Assert.IsType<NotFoundObjectResult>(await outro.Obter(s.Id, default));
        Assert.IsType<NotFoundObjectResult>(await outro.Editar(s.Id, Edicao(1), default));
        Assert.IsType<NotFoundObjectResult>(await outro.BuscarCliente(new()
            { RascunhoId = s.Id, Versao = 1, Nome = "Luiza Fictícia" }, default));
        Assert.IsType<NotFoundObjectResult>(await outro.ConfirmarCliente(new()
            { RascunhoId = s.Id, Versao = 1, ClienteId = 1, Confirmado = true }, default));
        Assert.IsType<NotFoundObjectResult>(outro.Descartar(s.Id, 1));
        await SemGravacoes(banco);
    }

    [Fact]
    public async Task ClienteDeForaDaBuscaOuSemConfirmacaoNaoVincula()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var s = Guardar(store);
        var c = Criar(banco, store);
        await c.Abrir(new() { InterpretacaoId = s.Id }, default);
        Assert.IsType<BadRequestObjectResult>(await c.ConfirmarCliente(new()
            { RascunhoId = s.Id, Versao = 1, ClienteId = 1 }, default));
        Assert.IsType<UnprocessableEntityObjectResult>(await c.ConfirmarCliente(new()
            { RascunhoId = s.Id, Versao = 1, ClienteId = 2, Confirmado = true }, default));
        Assert.Null(store.Rascunhos.Obter(Dono, s.Id)!.Rascunho!.Cliente);
        Assert.Equal(1L, store.Rascunhos.Obter(Dono, s.Id)!.Versao);
    }

    [Fact]
    public async Task ClienteInativadoDepoisDaBuscaNaoVincula()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var s = Guardar(store);
        var c = Criar(banco, store);
        await c.Abrir(new() { InterpretacaoId = s.Id }, default);
        (await banco.Clientes.FindAsync(1))!.Ativo = false;
        await banco.SaveChangesAsync();
        banco.ChangeTracker.Clear();
        Assert.IsType<UnprocessableEntityObjectResult>(await c.ConfirmarCliente(new()
            { RascunhoId = s.Id, Versao = 1, ClienteId = 1, Confirmado = true }, default));
    }

    [Fact]
    public async Task RevisaoCompletaRecalculaTotalMasNaoRegistraVenda()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var (c, id) = await Confirmar(banco, store);
        var json = Json(await c.Editar(id, Edicao(2), default));
        Assert.Equal(3L, json.GetProperty("versao").GetInt64());
        Assert.Equal(12m, json.GetProperty("revisao").GetProperty("Total").GetDecimal());
        Assert.True(json.GetProperty("revisao").GetProperty("RevisaoCompleta").GetBoolean());
        Assert.False(json.GetProperty("revisao").GetProperty("PodeRegistrar").GetBoolean());
        Assert.False(json.GetProperty("podeRegistrar").GetBoolean());
        await SemGravacoes(banco);
    }

    [Fact]
    public async Task PrecoFalsoNaoAlteraCatalogoNemConfirmaItem()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var (c, id) = await Confirmar(banco, store);
        var dto = Edicao(2);
        dto.Itens![0]!.PrecoExibidoConfirmado = 1m;
        var json = Json(await c.Editar(id, dto, default));
        Assert.Equal(12m, json.GetProperty("revisao").GetProperty("Total").GetDecimal());
        Assert.False(json.GetProperty("revisao").GetProperty("RevisaoCompleta").GetBoolean());
        Assert.Null(store.Rascunhos.Obter(Dono, id)!.Rascunho!.Itens[0].PrecoConfirmado);
        await SemGravacoes(banco);
    }

    [Fact]
    public async Task NovoPrecoAposConfirmacaoReabrePendencia()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var (c, id) = await Confirmar(banco, store);
        await c.Editar(id, Edicao(2), default);
        (await banco.Produtos.FindAsync(1))!.PrecoTroca = 7m;
        await banco.SaveChangesAsync();
        banco.ChangeTracker.Clear();
        var json = Json(await c.Obter(id, default));
        Assert.Equal(14m, json.GetProperty("revisao").GetProperty("Total").GetDecimal());
        Assert.False(json.GetProperty("revisao").GetProperty("RevisaoCompleta").GetBoolean());
    }

    [Fact]
    public async Task EnderecoDiferenteOuPagamentoParcialNaoCompletamRevisao()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var (c, id) = await Confirmar(banco, store);
        var dto = Edicao(2);
        dto.Endereco = "Outro endereço";
        dto.Pagamento = PagamentoRascunho.PixRecebido;
        dto.ValorRecebidoConfirmado = 5m;
        var json = Json(await c.Editar(id, dto, default));
        var revisao = json.GetProperty("revisao");
        Assert.False(revisao.GetProperty("RevisaoCompleta").GetBoolean());
        var pendencias = revisao.GetProperty("Pendencias").EnumerateArray().Select(p => p.GetString()).ToArray();
        Assert.Contains(pendencias, p => p!.Contains("Endereço diferente"));
        Assert.Contains(pendencias, p => p!.Contains("valor integral"));
        await SemGravacoes(banco);
    }

    [Fact]
    public async Task VersaoAntigaNaoEditaNemDescarta()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var (c, id) = await Confirmar(banco, store);
        Assert.IsType<ConflictObjectResult>(await c.Editar(id, Edicao(1), default));
        Assert.IsType<ConflictObjectResult>(c.Descartar(id, 1));
        Assert.IsType<NoContentResult>(c.Descartar(id, 2));
        Assert.IsType<NotFoundObjectResult>(await c.Obter(id, default));
    }

    [Fact]
    public async Task NovaBuscaInvalidaConfirmacoesEClienteAnterior()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var (c, id) = await Confirmar(banco, store);
        await c.Editar(id, Edicao(2), default);
        Json(await c.BuscarCliente(new() { RascunhoId = id, Versao = 3, Nome = "Outro Teste" }, default));
        var s = store.Rascunhos.Obter(Dono, id)!;
        Assert.Null(s.Rascunho!.Cliente);
        Assert.Null(s.Rascunho.Pagamento);
        Assert.Null(s.Rascunho.Itens[0].PrecoConfirmado);
        Assert.Equal(2, Assert.Single(s.Busca!.Candidatos).Id);
    }

    [Fact]
    public async Task CadastroNovoSoRevisaSemCriarCliente()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var s = Guardar(store);
        var c = Criar(banco, store);
        await c.Abrir(new() { InterpretacaoId = s.Id }, default);
        var json = Json(await c.RevisarCadastro(new()
        {
            RascunhoId = s.Id, Versao = 1, Nome = "Pessoa Nova",
            Telefone = "88900000009", Endereco = "Rua Nova", Entrega = true
        }, default));
        var cadastro = json.GetProperty("cadastroProposto");
        Assert.True(cadastro.GetProperty("RevisaoCompleta").GetBoolean());
        Assert.False(cadastro.GetProperty("PodeCadastrar").GetBoolean());
        Assert.Equal(2, await banco.Clientes.CountAsync());
        Assert.Null(store.Rascunhos.Obter(Dono, s.Id)!.Rascunho!.Cliente);
        await SemGravacoes(banco);
    }

    [Fact]
    public async Task CadastroDuplicadoFicaPendente()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var s = Guardar(store);
        var c = Criar(banco, store);
        await c.Abrir(new() { InterpretacaoId = s.Id }, default);
        var json = Json(await c.RevisarCadastro(new()
        {
            RascunhoId = s.Id, Versao = 1, Nome = "Luiza Fictícia",
            Telefone = "88900000002", Entrega = false
        }, default));
        Assert.False(json.GetProperty("cadastroProposto").GetProperty("RevisaoCompleta").GetBoolean());
        Assert.Equal(2, await banco.Clientes.CountAsync());
    }

    [Fact]
    public async Task QuantidadeInvalidaNaoAvancaVersao()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var (c, id) = await Confirmar(banco, store);
        var dto = Edicao(2);
        dto.Itens![0]!.Quantidade = -1;
        Assert.IsType<BadRequestObjectResult>(await c.Editar(id, dto, default));
        Assert.Equal(2L, store.Rascunhos.Obter(Dono, id)!.Versao);
    }

    [Fact]
    public async Task ProducaoESemUsuarioNaoAcessamCatalogoNemRascunho()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var s = Guardar(store);
        var prod = Criar(banco, store, ambiente: "Production");
        Assert.IsType<NotFoundResult>(await prod.Catalogo(default));
        Assert.IsType<NotFoundResult>(await prod.Abrir(new() { InterpretacaoId = s.Id }, default));
        var anonimo = Criar(banco, store, null);
        Assert.IsType<UnauthorizedResult>(await anonimo.Catalogo(default));
        Assert.IsType<UnauthorizedResult>(await anonimo.Abrir(new() { InterpretacaoId = s.Id }, default));
    }

    [Fact]
    public async Task CadastroHttpConfirmaUmaVezEVinculaSemVenda()
    {
        await using var banco = Banco();
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var s = Guardar(store);
        var c = Criar(banco, store);
        await c.Abrir(new() { InterpretacaoId = s.Id }, default);
        await c.RevisarCadastro(new() { RascunhoId = s.Id, Versao = 1,
            Nome = "Pessoa Nova", Telefone = "88900000009", Endereco = "Rua Nova", Entrega = true }, default);
        var registro = new RegistroClienteAssistenteServico(banco,
            new CadastroClienteAssistenteServico(banco, new ConsultaClienteAssistenteServico(banco)),
            new ClienteCadastroServico(banco));
        var dto = new CadastrarClienteHttpDto { RascunhoId = s.Id, Versao = 2 };
        Assert.IsType<BadRequestObjectResult>(await c.CadastrarCliente(dto, registro, default));
        dto.Confirmado = true;
        Assert.IsType<NotFoundObjectResult>(await Criar(banco, store, "outro").CadastrarCliente(dto, registro, default));
        Assert.Equal(2, await banco.Clientes.CountAsync());
        Assert.IsType<OkObjectResult>(await c.CadastrarCliente(dto, registro, default));
        Assert.IsType<ConflictObjectResult>(await c.CadastrarCliente(dto, registro, default));
        var atual = store.Rascunhos.Obter(Dono, s.Id)!;
        Assert.Equal(3L, atual.Versao);
        Assert.Equal("Pessoa Nova", atual.Rascunho!.Cliente!.Nome);
        Assert.Null(atual.CadastroProposto);
        Assert.Equal(3, await banco.Clientes.CountAsync());
        Assert.Empty(await banco.Vendas.ToListAsync());
        Assert.Empty(await banco.Pagamentos.ToListAsync());
    }

    [Fact]
    public void ReservaImpedeEdicaoDescarteEOutraReserva()
    {
        using var store = new PreviaHttpAssistenteServico(new Relogio());
        var s = Guardar(store);
        var r = store.Rascunhos;
        Assert.Equal(ResultadoAlteracaoRascunho.Ok, r.ReservarCadastro(Dono, s.Id, 0, out _));
        Assert.Equal(ResultadoAlteracaoRascunho.Conflito, r.Atualizar(Dono, s, out _));
        Assert.Equal(ResultadoAlteracaoRascunho.Conflito, r.Descartar(Dono, s.Id, 0));
        Assert.Equal(ResultadoAlteracaoRascunho.Conflito, r.ReservarCadastro(Dono, s.Id, 0, out _));
        r.LiberarCadastro(s.Id);
        Assert.Equal(ResultadoAlteracaoRascunho.Ok, r.Descartar(Dono, s.Id, 0));
    }

    private static SessaoRascunhoHttp Guardar(PreviaHttpAssistenteServico store) =>
        store.Rascunhos.GuardarInterpretacao(Dono, Pedido(), 1, 1)!;

    private static InterpretacaoPedidoDto Pedido() => new()
    {
        Intencao = "registrar_venda", Cliente = "Luiza Fictícia",
        Endereco = "Rua das Flores, 85", ModalidadeRecebimento = "entrega",
        FormaPagamento = "pix", SituacaoPagamento = "prometido", PrevisaoPagamento = "amanhã",
        Itens = new() { new() { Produto = "Demoágua", Quantidade = 2, TipoVenda = "troca" } }
    };

    private static EditarRascunhoHttpDto Edicao(long versao) => new()
    {
        Versao = versao, Entrega = true, RecebimentoConfirmado = true, Endereco = "Rua das Flores, 85",
        Pagamento = PagamentoRascunho.PixPendente, Vencimento = new DateOnly(2026, 12, 31),
        VaziosDevolvidos = 2, Itens = new()
        {
            new() { ProdutoId = 1, Quantidade = 2, Modalidade = ModalidadeVenda.Troca, PrecoExibidoConfirmado = 6m }
        }
    };

    private static async Task<(AssistenteRascunhosController, Guid)> Confirmar(
        SimonAguasContexto banco, PreviaHttpAssistenteServico store)
    {
        var s = Guardar(store);
        var c = Criar(banco, store);
        Json(await c.Abrir(new() { InterpretacaoId = s.Id }, default));
        Json(await c.ConfirmarCliente(new()
            { RascunhoId = s.Id, Versao = 1, ClienteId = 1, Confirmado = true }, default));
        return (c, s.Id);
    }

    private static ControllerContext Contexto(string? usuario)
    {
        var ctx = new DefaultHttpContext();
        ctx.User = usuario is null ? new ClaimsPrincipal(new ClaimsIdentity()) :
            new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, usuario) }, "Teste"));
        return new ControllerContext { HttpContext = ctx };
    }

    private static AssistenteRascunhosController Criar(SimonAguasContexto banco,
        PreviaHttpAssistenteServico store, string? usuario = Dono, string ambiente = "Development")
    {
        var vendas = new VendaServico(banco);
        var clientes = new ConsultaClienteAssistenteServico(banco);
        return new(new Ambiente { EnvironmentName = ambiente }, store, clientes,
            new PreparacaoItensAssistenteServico(banco, vendas),
            new MontagemRascunhoVendaServico(banco, vendas),
            new CadastroClienteAssistenteServico(banco, clientes))
        { ControllerContext = Contexto(usuario) };
    }

    private static JsonElement Json(IActionResult resultado) =>
        JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(resultado).Value);

    private static SimonAguasContexto Banco()
    {
        var opcoes = new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var banco = new SimonAguasContexto(opcoes);
        banco.Database.EnsureCreated();
        banco.Clientes.AddRange(
            new Cliente { Id = 1, Nome = "Luiza Fictícia", Telefone = "88900000002",
                Endereco = "Rua das Flores, 85", Ativo = true, IdSincronizacao = Guid.NewGuid() },
            new Cliente { Id = 2, Nome = "Outro Teste", Ativo = true, IdSincronizacao = Guid.NewGuid() });
        banco.Produtos.Add(new Produto { Id = 1, Nome = "Demoágua", Ativo = true,
            PrecoTroca = 6m, PrecoCompleto = 26m, IdSincronizacao = Guid.NewGuid() });
        banco.SaveChanges();
        banco.ChangeTracker.Clear();
        return banco;
    }

    private static async Task SemGravacoes(SimonAguasContexto banco)
    {
        Assert.False(banco.ChangeTracker.HasChanges());
        Assert.Empty(await banco.Vendas.ToListAsync());
        Assert.Empty(await banco.Pagamentos.ToListAsync());
        Assert.Empty(await banco.EmprestimosGarrafao.ToListAsync());
        Assert.Empty(await banco.ContasReceber.ToListAsync());
        Assert.Empty(await banco.MovimentacoesEstoque.ToListAsync());
        Assert.Equal(2, await banco.Clientes.CountAsync());
    }
}
