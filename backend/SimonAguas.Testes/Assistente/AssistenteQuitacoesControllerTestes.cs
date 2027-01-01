using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using SimonAguas.API.Controllers;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class AssistenteQuitacoesControllerTestes
{
    private sealed class Ambiente : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "SimonAguas.API";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class Relogio : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class ServicoFalso : IQuitacaoAssistenteServico
    {
        public bool SessaoValida { get; set; } = true;
        public bool FalharRegistro { get; set; }
        public bool ContaAlterada { get; set; }
        public bool ClienteInvalido { get; set; }
        public int Consultas { get; private set; }
        public int Preparacoes { get; private set; }
        public int Registros => _registros;
        private int _registros;
        public RevisaoQuitacaoHttpAssistente? UltimaRevisao { get; private set; }
        private PagamentoQuitacaoAssistenteDto? _persistido;
        private string? _donoPersistido;
        private string? _usuarioAtual;
        private readonly Guid _contaChave = Guid.NewGuid();

        public Task<bool> SessaoValidaAsync(string usuarioId, CancellationToken token)
        {
            _usuarioAtual = usuarioId;
            return Task.FromResult(SessaoValida);
        }

        public Task<ResultadoBuscaClienteDto> BuscarClienteAsync(
            string? nome, string? telefone, CancellationToken token)
        {
            Consultas++;
            return Task.FromResult(new ResultadoBuscaClienteDto(
                "candidato_unico", "Confirme o cliente",
                new List<CandidatoClienteDto>
                {
                    new(2, "João Teste", null, true, "nome_exato")
                }, 1));
        }

        public Task<ResultadoContasQuitacaoAssistente> ConsultarContasAsync(
            ConsultarContasQuitacaoHttpDto dto, CancellationToken token)
        {
            Consultas++;
            if (ClienteInvalido || dto.ClienteId != 2 || !dto.ClienteConfirmado)
                return Task.FromResult(new ResultadoContasQuitacaoAssistente(
                    null, [], "Cliente inválido"));

            return Task.FromResult(new ResultadoContasQuitacaoAssistente(
                new ClienteConfirmadoDto(2, "João Teste", null, null),
                new List<ContaQuitacaoAssistenteDto>
                {
                    new(10, 22, new DateTime(2026, 12, 30), null,
                        "PixPendente", 18m, 0m, 18m, false)
                }, null));
        }

        public Task<ResultadoPreparacaoQuitacaoAssistente> PrepararAsync(
            PrepararQuitacaoHttpDto dto, CancellationToken token)
        {
            Preparacoes++;
            if (ClienteInvalido || dto.ClienteId != 2 || dto.ContaId != 10 ||
                dto.ValorRecebido != 18m || !dto.Recebido || !dto.FormaPagamento.HasValue)
                return Task.FromResult(new ResultadoPreparacaoQuitacaoAssistente(
                    null, "Conta ou valor inválido"));

            return Task.FromResult(new ResultadoPreparacaoQuitacaoAssistente(
                new DadosQuitacaoHttpAssistente(2, "João Teste", 10, _contaChave,
                    22, 18m, dto.FormaPagamento.Value), null));
        }

        public Task<ResultadoRegistroQuitacaoAssistente> RegistrarAsync(
            RevisaoQuitacaoHttpAssistente revisao, CancellationToken token)
        {
            Interlocked.Increment(ref _registros);
            UltimaRevisao = revisao;

            if (FalharRegistro)
                throw new InvalidOperationException("Detalhe privado de teste");

            if (ContaAlterada)
                return Task.FromResult(new ResultadoRegistroQuitacaoAssistente(
                    null, "A conta mudou.", false));

            _donoPersistido = _usuarioAtual;
            _persistido = new PagamentoQuitacaoAssistenteDto(
                8, revisao.Id, revisao.Dados.VendaId, revisao.Dados.SaldoPendente,
                revisao.Dados.FormaPagamento.ToString(),
                new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc),
                "lucas");
            return Task.FromResult(new ResultadoRegistroQuitacaoAssistente(
                _persistido, null, false));
        }

        public Task<PagamentoQuitacaoAssistenteDto?> RecuperarAsync(
            string usuarioId, Guid id, CancellationToken token) =>
            Task.FromResult(_persistido?.IdSincronizacao == id && _donoPersistido == usuarioId
                ? _persistido : null);
    }

    private static AssistenteQuitacoesController Criar(
        QuitacoesHttpAssistenteServico store, ServicoFalso servico,
        string? usuario = "dono", string ambiente = "Development")
    {
        var contexto = new DefaultHttpContext();
        contexto.User = usuario is null
            ? new ClaimsPrincipal(new ClaimsIdentity())
            : new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, usuario) }, "Teste"));

        return new AssistenteQuitacoesController(
            new Ambiente { EnvironmentName = ambiente }, servico, store)
        { ControllerContext = new ControllerContext { HttpContext = contexto } };
    }

    private static PrepararQuitacaoHttpDto Dados() => new()
    {
        Nome = "João Teste",
        ClienteId = 2,
        ClienteConfirmado = true,
        ContaId = 10,
        ValorRecebido = 18m,
        FormaPagamento = FormaPagamento.Pix,
        Recebido = true
    };

    private static async Task<ConfirmarQuitacaoHttpDto> Abrir(
        AssistenteQuitacoesController c)
    {
        var ok = Assert.IsType<OkObjectResult>(await c.Revisar(Dados(), default));
        var json = JsonSerializer.SerializeToElement(ok.Value);
        Assert.True(json.GetProperty("somenteRevisao").GetBoolean());
        return new()
        {
            QuitacaoId = json.GetProperty("quitacaoId").GetGuid(),
            Versao = json.GetProperty("versao").GetInt64(),
            Confirmado = true
        };
    }

    [Fact]
    public async Task BuscaEConsultaNaoRegistramPagamento()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        Assert.IsType<OkObjectResult>(
            await c.BuscarCliente(new() { Nome = "João Teste" }, default));
        var ok = Assert.IsType<OkObjectResult>(await c.ConsultarContas(
            new() { Nome = "João Teste", ClienteId = 2, ClienteConfirmado = true }, default));

        var json = JsonSerializer.SerializeToElement(ok.Value);
        Assert.True(json.GetProperty("somenteConsulta").GetBoolean());
        Assert.Equal(18m, json.GetProperty("totalPendente").GetDecimal());
        Assert.Equal(2, fake.Consultas);
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task ConsultaExigeClienteConfirmado()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        Assert.IsType<BadRequestObjectResult>(await c.ConsultarContas(
            new() { Nome = "João Teste", ClienteId = 2 }, default));
        Assert.Equal(0, fake.Consultas);
    }

    [Fact]
    public async Task RevisaoNaoRegistraPagamento()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var dto = await Abrir(Criar(store, fake));

        Assert.NotEqual(Guid.Empty, dto.QuitacaoId);
        Assert.Equal(1L, dto.Versao);
        Assert.Equal(1, fake.Preparacoes);
        Assert.Equal(0, fake.Registros);
        Assert.Equal(18m, store.Obter("dono", dto.QuitacaoId)!.Dados.SaldoPendente);
    }

    [Theory]
    [InlineData("recebido")]
    [InlineData("cliente")]
    [InlineData("forma")]
    [InlineData("valor")]
    [InlineData("centavos")]
    public async Task DadosInvalidosSaoBloqueadosAntesDaPreparacao(string campo)
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var dto = Dados();
        switch (campo)
        {
            case "recebido": dto.Recebido = false; break;
            case "cliente": dto.ClienteConfirmado = false; break;
            case "forma": dto.FormaPagamento = (FormaPagamento)99; break;
            case "valor": dto.ValorRecebido = 0; break;
            case "centavos": dto.ValorRecebido = 18.001m; break;
        }

        Assert.IsType<BadRequestObjectResult>(await Criar(store, fake).Revisar(dto, default));
        Assert.Equal(0, fake.Preparacoes);
        Assert.Equal(0, fake.Registros);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(19)]
    public async Task ValorDiferenteDoSaldoNaoGeraRevisao(int valor)
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var dto = Dados();
        dto.ValorRecebido = valor;

        Assert.IsType<UnprocessableEntityObjectResult>(await Criar(store, fake).Revisar(dto, default));
        Assert.Equal(1, fake.Preparacoes);
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task ClienteNaoConfirmavelNaoGeraRevisao()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso { ClienteInvalido = true };

        Assert.IsType<UnprocessableEntityObjectResult>(
            await Criar(store, fake).Revisar(Dados(), default));
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task SemConfirmacaoNaoConsomeRevisao()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        var dto = await Abrir(c);
        dto.Confirmado = false;

        Assert.IsType<BadRequestObjectResult>(await c.Registrar(dto, default));
        Assert.NotNull(store.Obter("dono", dto.QuitacaoId));
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task VersaoIncorretaNaoConsomeRevisao()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        var dto = await Abrir(c);
        dto.Versao++;

        Assert.IsType<ConflictObjectResult>(await c.Registrar(dto, default));
        Assert.NotNull(store.Obter("dono", dto.QuitacaoId));
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task OutroUsuarioNaoAcessaNemRegistraRevisao()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var dto = await Abrir(Criar(store, fake));
        var outro = Criar(store, fake, "outro");

        Assert.IsType<NotFoundObjectResult>(await outro.Obter(dto.QuitacaoId, default));
        Assert.IsType<NotFoundObjectResult>(await outro.Registrar(dto, default));
        Assert.IsType<NotFoundObjectResult>(await outro.Descartar(dto.QuitacaoId, default, dto.Versao));
        Assert.NotNull(store.Obter("dono", dto.QuitacaoId));
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task ConfirmacaoUsaDadosDaRevisaoEUmaUnicaChamada()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        var dto = await Abrir(c);

        var ok = Assert.IsType<OkObjectResult>(await c.Registrar(dto, default));
        var json = JsonSerializer.SerializeToElement(ok.Value);
        Assert.Equal(dto.QuitacaoId, json.GetProperty("idSincronizacao").GetGuid());
        Assert.Equal("registrada", json.GetProperty("situacao").GetString());

        Assert.Equal(10, fake.UltimaRevisao!.Dados.ContaId);
        Assert.Equal(22, fake.UltimaRevisao.Dados.VendaId);
        Assert.Equal(18m, fake.UltimaRevisao.Dados.SaldoPendente);
        Assert.Equal(FormaPagamento.Pix, fake.UltimaRevisao.Dados.FormaPagamento);
        Assert.IsType<NotFoundObjectResult>(await c.Registrar(dto, default));
        Assert.Equal(1, fake.Registros);
    }

    [Fact]
    public async Task ContaAlteradaBloqueiaRegistroSemPermitirRepeticao()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso { ContaAlterada = true };
        var c = Criar(store, fake);
        var dto = await Abrir(c);

        Assert.IsType<UnprocessableEntityObjectResult>(await c.Registrar(dto, default));
        Assert.IsType<NotFoundObjectResult>(await c.Registrar(dto, default));
        Assert.Equal(1, fake.Registros);
    }

    [Fact]
    public async Task FalhaNaoExpoeErroPrivadoENaoReutilizaRevisao()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso { FalharRegistro = true };
        var c = Criar(store, fake);
        var dto = await Abrir(c);

        var falha = Assert.IsType<ObjectResult>(await c.Registrar(dto, default));
        Assert.Equal(503, falha.StatusCode);
        Assert.DoesNotContain("privado", JsonSerializer.Serialize(falha.Value));
        Assert.IsType<NotFoundObjectResult>(await c.Registrar(dto, default));
        Assert.Equal(1, fake.Registros);
    }

    [Fact]
    public async Task DescarteImpedeRegistrar()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        var dto = await Abrir(c);

        Assert.IsType<NoContentResult>(await c.Descartar(dto.QuitacaoId, default, dto.Versao));
        Assert.IsType<NotFoundObjectResult>(await c.Registrar(dto, default));
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task RecuperacaoIndependeDoArmazenamentoTemporario()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        var dto = await Abrir(c);
        Assert.IsType<OkObjectResult>(await c.Registrar(dto, default));

        using var novoStore = new QuitacoesHttpAssistenteServico(new Relogio());
        var novo = Criar(novoStore, fake);
        var recuperado = Assert.IsType<OkObjectResult>(await novo.Recuperar(dto.QuitacaoId, default));
        var json = JsonSerializer.SerializeToElement(recuperado.Value);

        Assert.Equal("ja_registrada", json.GetProperty("situacao").GetString());
        Assert.Equal(8, json.GetProperty("pagamentoId").GetInt32());
        Assert.Equal(1, fake.Registros);

        Assert.IsType<NotFoundObjectResult>(
            await Criar(novoStore, fake, "outro").Recuperar(dto.QuitacaoId, default));
    }

    [Fact]
    public async Task ProducaoNaoPermiteAcesso()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        Assert.IsType<NotFoundResult>(
            await Criar(store, fake, ambiente: "Production").Revisar(Dados(), default));
        Assert.Equal(0, fake.Preparacoes);
    }

    [Fact]
    public async Task SemIdentificacaoNaoPermiteAcesso()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        Assert.IsType<UnauthorizedResult>(
            await Criar(store, fake, usuario: null).Revisar(Dados(), default));
        Assert.Equal(0, fake.Preparacoes);
    }

    [Fact]
    public async Task SessaoInvalidaImpedeConsumirRevisao()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        var dto = await Abrir(c);
        fake.SessaoValida = false;

        var resposta = Assert.IsType<StatusCodeResult>(await c.Registrar(dto, default));
        Assert.Equal(403, resposta.StatusCode);
        Assert.NotNull(store.Obter("dono", dto.QuitacaoId));
        Assert.Equal(0, fake.Registros);
    }
}
