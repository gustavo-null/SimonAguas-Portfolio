using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using SimonAguas.API.Controllers;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class AssistenteDevolucoesControllerTestes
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

    private sealed class ServicoFalso : IDevolucaoAssistenteServico
    {
        public bool SessaoValida { get; set; } = true;
        public bool FalharRegistro { get; set; }
        public bool EmprestimoAlterado { get; set; }
        public bool ClienteInvalido { get; set; }
        public int Consultas { get; private set; }
        public int Preparacoes { get; private set; }
        public int Registros => _registros;
        private int _registros;
        public RevisaoDevolucaoHttpAssistente? UltimaRevisao { get; private set; }
        private RegistroDevolucaoAssistenteDto? _persistido;
        private string? _donoPersistido;
        private string? _usuarioAtual;
        private readonly Guid _emprestimoChave = Guid.NewGuid();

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

        public Task<ResultadoEmprestimosDevolucaoAssistente> ConsultarEmprestimosAsync(
            ConsultarEmprestimosDevolucaoHttpDto dto, CancellationToken token)
        {
            Consultas++;
            if (ClienteInvalido || dto.ClienteId != 2 || !dto.ClienteConfirmado)
                return Task.FromResult(new ResultadoEmprestimosDevolucaoAssistente(
                    null, [], "Cliente inválido"));

            return Task.FromResult(new ResultadoEmprestimosDevolucaoAssistente(
                new ClienteConfirmadoDto(2, "João Teste", null, null),
                new List<EmprestimoDevolucaoAssistenteDto>
                {
                    new(4, 1, "Demoágua", 22, new DateOnly(2026, 12, 30), 2, 2)
                }, null));
        }

        public Task<ResultadoPreparacaoDevolucaoAssistente> PrepararAsync(
            PrepararDevolucaoHttpDto dto, CancellationToken token)
        {
            Preparacoes++;
            if (ClienteInvalido || dto.ClienteId != 2 || dto.EmprestimoId != 4 ||
                dto.ProdutoId != 1 || dto.SaldoConferido != 2 ||
                dto.Quantidade <= 0 || dto.Quantidade > 2 || !dto.Recebido)
                return Task.FromResult(new ResultadoPreparacaoDevolucaoAssistente(
                    null, "Empréstimo, marca ou quantidade inválida"));

            return Task.FromResult(new ResultadoPreparacaoDevolucaoAssistente(
                new DadosDevolucaoHttpAssistente(2, "João Teste", 4, _emprestimoChave,
                    1, "Demoágua", 2, dto.Quantidade), null));
        }

        public Task<ResultadoRegistroDevolucaoAssistente> RegistrarAsync(
            RevisaoDevolucaoHttpAssistente revisao, CancellationToken token)
        {
            Interlocked.Increment(ref _registros);
            UltimaRevisao = revisao;

            if (FalharRegistro)
                throw new InvalidOperationException("Detalhe privado de teste");

            if (EmprestimoAlterado)
                return Task.FromResult(new ResultadoRegistroDevolucaoAssistente(
                    null, "O empréstimo mudou.", false));

            _donoPersistido = _usuarioAtual;
            _persistido = new RegistroDevolucaoAssistenteDto(
                8, revisao.Id, revisao.Dados.EmprestimoId, revisao.Dados.ClienteId,
                revisao.Dados.ProdutoId, revisao.Dados.Quantidade,
                new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc),
                "lucas");
            return Task.FromResult(new ResultadoRegistroDevolucaoAssistente(
                _persistido, null, false));
        }

        public Task<RegistroDevolucaoAssistenteDto?> RecuperarAsync(
            string usuarioId, Guid id, CancellationToken token) =>
            Task.FromResult(_persistido?.IdSincronizacao == id && _donoPersistido == usuarioId
                ? _persistido : null);
    }

    private static AssistenteDevolucoesController Criar(
        DevolucoesHttpAssistenteServico store, ServicoFalso servico,
        string? usuario = "dono", string ambiente = "Development")
    {
        var contexto = new DefaultHttpContext();
        contexto.User = usuario is null
            ? new ClaimsPrincipal(new ClaimsIdentity())
            : new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, usuario) }, "Teste"));

        return new AssistenteDevolucoesController(
            new Ambiente { EnvironmentName = ambiente }, servico, store)
        { ControllerContext = new ControllerContext { HttpContext = contexto } };
    }

    private static PrepararDevolucaoHttpDto Dados() => new()
    {
        Nome = "João Teste",
        ClienteId = 2,
        ClienteConfirmado = true,
        EmprestimoId = 4,
        ProdutoId = 1,
        SaldoConferido = 2,
        Quantidade = 1,
        Recebido = true
    };

    private static async Task<ConfirmarDevolucaoHttpDto> Abrir(
        AssistenteDevolucoesController c)
    {
        var ok = Assert.IsType<OkObjectResult>(await c.Revisar(Dados(), default));
        var json = JsonSerializer.SerializeToElement(ok.Value);
        Assert.True(json.GetProperty("somenteRevisao").GetBoolean());
        return new()
        {
            DevolucaoId = json.GetProperty("devolucaoId").GetGuid(),
            Versao = json.GetProperty("versao").GetInt64(),
            Confirmado = true
        };
    }

    [Fact]
    public async Task BuscaEConsultaNaoRegistramDevolucao()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        Assert.IsType<OkObjectResult>(
            await c.BuscarCliente(new() { Nome = "João Teste" }, default));
        var ok = Assert.IsType<OkObjectResult>(await c.ConsultarEmprestimos(
            new() { Nome = "João Teste", ClienteId = 2, ClienteConfirmado = true }, default));

        var json = JsonSerializer.SerializeToElement(ok.Value);
        Assert.True(json.GetProperty("somenteConsulta").GetBoolean());
        Assert.Equal(2L, json.GetProperty("totalPendente").GetInt64());
        Assert.Equal(2, fake.Consultas);
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task ConsultaExigeClienteConfirmado()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        Assert.IsType<BadRequestObjectResult>(await c.ConsultarEmprestimos(
            new() { Nome = "João Teste", ClienteId = 2 }, default));
        Assert.Equal(0, fake.Consultas);
    }

    [Fact]
    public async Task RevisaoNaoRegistraDevolucao()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var dto = await Abrir(Criar(store, fake));

        Assert.NotEqual(Guid.Empty, dto.DevolucaoId);
        Assert.Equal(1L, dto.Versao);
        Assert.Equal(1, fake.Preparacoes);
        Assert.Equal(0, fake.Registros);
        Assert.Equal(2, store.Obter("dono", dto.DevolucaoId)!.Dados.SaldoPendente);
    }

    [Theory]
    [InlineData("recebido")]
    [InlineData("cliente")]
    [InlineData("produto")]
    [InlineData("quantidade")]
    [InlineData("excesso")]
    public async Task DadosInvalidosSaoBloqueadosAntesDaPreparacao(string campo)
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var dto = Dados();
        switch (campo)
        {
            case "recebido": dto.Recebido = false; break;
            case "cliente": dto.ClienteConfirmado = false; break;
            case "produto": dto.ProdutoId = 0; break;
            case "quantidade": dto.Quantidade = 0; break;
            case "excesso": dto.Quantidade = 3; break;
        }

        Assert.IsType<BadRequestObjectResult>(await Criar(store, fake).Revisar(dto, default));
        Assert.Equal(0, fake.Preparacoes);
        Assert.Equal(0, fake.Registros);
    }

    [Theory]
    [InlineData("marca")]
    [InlineData("saldo")]
    public async Task MarcaOuSaldoDivergenteNaoGeraRevisao(string campo)
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var dto = Dados();
        if (campo == "marca") dto.ProdutoId = 9;
        else dto.SaldoConferido = 3;

        Assert.IsType<UnprocessableEntityObjectResult>(await Criar(store, fake).Revisar(dto, default));
        Assert.Equal(1, fake.Preparacoes);
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task ClienteNaoConfirmavelNaoGeraRevisao()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso { ClienteInvalido = true };

        Assert.IsType<UnprocessableEntityObjectResult>(
            await Criar(store, fake).Revisar(Dados(), default));
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task SemConfirmacaoNaoConsomeRevisao()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        var dto = await Abrir(c);
        dto.Confirmado = false;

        Assert.IsType<BadRequestObjectResult>(await c.Registrar(dto, default));
        Assert.NotNull(store.Obter("dono", dto.DevolucaoId));
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task VersaoIncorretaNaoConsomeRevisao()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        var dto = await Abrir(c);
        dto.Versao++;

        Assert.IsType<ConflictObjectResult>(await c.Registrar(dto, default));
        Assert.NotNull(store.Obter("dono", dto.DevolucaoId));
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task OutroUsuarioNaoAcessaNemRegistraRevisao()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var dto = await Abrir(Criar(store, fake));
        var outro = Criar(store, fake, "outro");

        Assert.IsType<NotFoundObjectResult>(await outro.Obter(dto.DevolucaoId, default));
        Assert.IsType<NotFoundObjectResult>(await outro.Registrar(dto, default));
        Assert.IsType<NotFoundObjectResult>(await outro.Descartar(dto.DevolucaoId, default, dto.Versao));
        Assert.NotNull(store.Obter("dono", dto.DevolucaoId));
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task ConfirmacaoUsaDadosDaRevisaoEUmaUnicaChamada()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        var dto = await Abrir(c);

        var ok = Assert.IsType<OkObjectResult>(await c.Registrar(dto, default));
        var json = JsonSerializer.SerializeToElement(ok.Value);
        Assert.Equal(dto.DevolucaoId, json.GetProperty("idSincronizacao").GetGuid());
        Assert.Equal("registrada", json.GetProperty("situacao").GetString());

        Assert.Equal(4, fake.UltimaRevisao!.Dados.EmprestimoId);
        Assert.Equal(1, fake.UltimaRevisao.Dados.ProdutoId);
        Assert.Equal(2, fake.UltimaRevisao.Dados.SaldoPendente);
        Assert.Equal(1, fake.UltimaRevisao.Dados.Quantidade);
        Assert.IsType<NotFoundObjectResult>(await c.Registrar(dto, default));
        Assert.Equal(1, fake.Registros);
    }

    [Fact]
    public async Task EmprestimoAlteradoBloqueiaRegistroSemPermitirRepeticao()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso { EmprestimoAlterado = true };
        var c = Criar(store, fake);
        var dto = await Abrir(c);

        Assert.IsType<UnprocessableEntityObjectResult>(await c.Registrar(dto, default));
        Assert.IsType<NotFoundObjectResult>(await c.Registrar(dto, default));
        Assert.Equal(1, fake.Registros);
    }

    [Fact]
    public async Task FalhaNaoExpoeErroPrivadoENaoReutilizaRevisao()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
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
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        var dto = await Abrir(c);

        Assert.IsType<NoContentResult>(await c.Descartar(dto.DevolucaoId, default, dto.Versao));
        Assert.IsType<NotFoundObjectResult>(await c.Registrar(dto, default));
        Assert.Equal(0, fake.Registros);
    }

    [Fact]
    public async Task RecuperacaoIndependeDoArmazenamentoTemporario()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        var dto = await Abrir(c);
        Assert.IsType<OkObjectResult>(await c.Registrar(dto, default));

        using var novoStore = new DevolucoesHttpAssistenteServico(new Relogio());
        var novo = Criar(novoStore, fake);
        var recuperado = Assert.IsType<OkObjectResult>(await novo.Recuperar(dto.DevolucaoId, default));
        var json = JsonSerializer.SerializeToElement(recuperado.Value);

        Assert.Equal("ja_registrada", json.GetProperty("situacao").GetString());
        Assert.Equal(8, json.GetProperty("registroDevolucaoId").GetInt32());
        Assert.Equal(1, fake.Registros);

        Assert.IsType<NotFoundObjectResult>(
            await Criar(novoStore, fake, "outro").Recuperar(dto.DevolucaoId, default));
    }

    [Fact]
    public async Task ProducaoNaoPermiteAcesso()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        Assert.IsType<NotFoundResult>(
            await Criar(store, fake, ambiente: "Production").Revisar(Dados(), default));
        Assert.Equal(0, fake.Preparacoes);
    }

    [Fact]
    public async Task SemIdentificacaoNaoPermiteAcesso()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        Assert.IsType<UnauthorizedResult>(
            await Criar(store, fake, usuario: null).Revisar(Dados(), default));
        Assert.Equal(0, fake.Preparacoes);
    }

    [Fact]
    public async Task SessaoInvalidaImpedeConsumirRevisao()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var fake = new ServicoFalso();
        var c = Criar(store, fake);
        var dto = await Abrir(c);
        fake.SessaoValida = false;

        var resposta = Assert.IsType<StatusCodeResult>(await c.Registrar(dto, default));
        Assert.Equal(403, resposta.StatusCode);
        Assert.NotNull(store.Obter("dono", dto.DevolucaoId));
        Assert.Equal(0, fake.Registros);
    }
}
