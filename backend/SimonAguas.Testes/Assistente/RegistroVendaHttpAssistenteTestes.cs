using System.Text.Json;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class RegistroVendaHttpAssistenteTestes
{
    private const string Dono = "funcionario-teste";

    private sealed class Relogio : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } =
            new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Agora;
    }

    [Fact]
    public void ConfirmacaoAusentePermaneceFalsa()
    {
        var dto = JsonSerializer.Deserialize<RegistrarVendaHttpDto>(
            "{}")!;

        Assert.False(dto.Confirmado);
        Assert.Equal(-1L, dto.Versao);
        Assert.Equal(Guid.Empty, dto.RascunhoId);
    }

    [Theory]
    [InlineData("ValorTotal")]
    [InlineData("ClienteId")]
    [InlineData("Itens")]
    [InlineData("PrecoUnitario")]
    [InlineData("FormaPagamento")]
    public void ContratoRejeitaCamposComerciaisInjetados(
        string campo)
    {
        var json = "{\"" + campo + "\":123}";

        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<RegistrarVendaHttpDto>(json));
    }

    [Fact]
    public void OutroUsuarioNaoReservaVenda()
    {
        var store = new RascunhosHttpAssistenteServico(
            new Relogio());

        var sessao = CriarSessao(store);

        var resultado = store.ReservarVenda(
            "outro-usuario",
            sessao.Id,
            sessao.Versao,
            out var reservada);

        Assert.Equal(
            ResultadoAlteracaoRascunho.Ausente,
            resultado);

        Assert.Null(reservada);
        Assert.NotNull(store.Obter(Dono, sessao.Id));
    }

    [Fact]
    public void VersaoDesatualizadaNaoReservaVenda()
    {
        var store = new RascunhosHttpAssistenteServico(
            new Relogio());

        var sessao = CriarSessao(store);

        var resultado = store.ReservarVenda(
            Dono,
            sessao.Id,
            sessao.Versao + 1,
            out var reservada);

        Assert.Equal(
            ResultadoAlteracaoRascunho.Conflito,
            resultado);

        Assert.Null(reservada);
    }

    [Fact]
    public void ReservaBloqueiaEdicaoDescarteECadastro()
    {
        var store = new RascunhosHttpAssistenteServico(
            new Relogio());

        var sessao = CriarSessao(store);

        Assert.Equal(
            ResultadoAlteracaoRascunho.Ok,
            store.ReservarVenda(
                Dono, sessao.Id, sessao.Versao, out _));

        Assert.Equal(
            ResultadoAlteracaoRascunho.Conflito,
            store.Atualizar(Dono, sessao, out _));

        Assert.Equal(
            ResultadoAlteracaoRascunho.Conflito,
            store.Descartar(Dono, sessao.Id, sessao.Versao));

        Assert.Equal(
            ResultadoAlteracaoRascunho.Conflito,
            store.ReservarCadastro(
                Dono, sessao.Id, sessao.Versao, out _));

        store.LiberarVenda(sessao.Id);
    }

    [Fact]
    public async Task SomenteUmaReservaSimultaneaEPermitida()
    {
        var store = new RascunhosHttpAssistenteServico(
            new Relogio());

        var sessao = CriarSessao(store);

        var tarefas = Enumerable.Range(0, 10)
            .Select(indice => Task.Run(() =>
                store.ReservarVenda(
                    Dono,
                    sessao.Id,
                    sessao.Versao,
                    out _)))
            .ToArray();

        var resultados = await Task.WhenAll(tarefas);

        Assert.Single(resultados,
            r => r == ResultadoAlteracaoRascunho.Ok);

        Assert.Equal(9, resultados.Count(
            r => r == ResultadoAlteracaoRascunho.Conflito));

        store.LiberarVenda(sessao.Id);
    }

    [Fact]
    public void ConclusaoRemoveRascunhoEImpedeReutilizacao()
    {
        var store = new RascunhosHttpAssistenteServico(
            new Relogio());

        var sessao = CriarSessao(store);

        Assert.Equal(
            ResultadoAlteracaoRascunho.Ok,
            store.ReservarVenda(
                Dono, sessao.Id, sessao.Versao, out _));

        store.ConcluirVenda(
            Dono,
            sessao.Id,
            sessao.Versao);

        store.LiberarVenda(sessao.Id);

        Assert.Null(store.Obter(Dono, sessao.Id));

        Assert.Equal(
            ResultadoAlteracaoRascunho.Ausente,
            store.ReservarVenda(
                Dono, sessao.Id, sessao.Versao, out _));

        Assert.Equal(
            ResultadoAlteracaoRascunho.Ausente,
            store.Atualizar(Dono, sessao, out _));
    }

    [Fact]
    public void SemReservaNaoPodeConcluirVenda()
    {
        var store = new RascunhosHttpAssistenteServico(
            new Relogio());

        var sessao = CriarSessao(store);

        Assert.Throws<InvalidOperationException>(() =>
            store.ConcluirVenda(
                Dono,
                sessao.Id,
                sessao.Versao));

        Assert.NotNull(store.Obter(Dono, sessao.Id));
    }

    [Fact]
    public void OutroUsuarioNaoPodeConcluirReserva()
    {
        var store = new RascunhosHttpAssistenteServico(
            new Relogio());

        var sessao = CriarSessao(store);

        store.ReservarVenda(
            Dono, sessao.Id, sessao.Versao, out _);

        Assert.Throws<InvalidOperationException>(() =>
            store.ConcluirVenda(
                "outro-usuario",
                sessao.Id,
                sessao.Versao));

        Assert.NotNull(store.Obter(Dono, sessao.Id));

        store.LiberarVenda(sessao.Id);
    }

    [Fact]
    public void FalhaPermiteNovaTentativaComMesmoIdentificador()
    {
        var store = new RascunhosHttpAssistenteServico(
            new Relogio());

        var sessao = CriarSessao(store);

        Assert.Equal(
            ResultadoAlteracaoRascunho.Ok,
            store.ReservarVenda(
                Dono, sessao.Id, sessao.Versao, out _));

        // Simula uma tentativa que não foi concluída.
        store.LiberarVenda(sessao.Id);

        Assert.Equal(
            ResultadoAlteracaoRascunho.Ok,
            store.ReservarVenda(
                Dono,
                sessao.Id,
                sessao.Versao,
                out var novaTentativa));

        Assert.Equal(sessao.Id, novaTentativa!.Id);
        Assert.Equal(sessao.Versao, novaTentativa.Versao);

        store.LiberarVenda(sessao.Id);
    }

    [Fact]
    public void RascunhoExpiradoNaoPodeSerReservado()
    {
        var relogio = new Relogio();

        var store = new RascunhosHttpAssistenteServico(
            relogio);

        var sessao = CriarSessao(store);

        relogio.Agora +=
            RascunhosHttpAssistenteServico.Validade;

        Assert.Equal(
            ResultadoAlteracaoRascunho.Ausente,
            store.ReservarVenda(
                Dono, sessao.Id, sessao.Versao, out _));
    }

    [Fact]
    public void ReservaProtegeRascunhoDuranteExpiracao()
    {
        var relogio = new Relogio();

        var store = new RascunhosHttpAssistenteServico(
            relogio);

        var sessao = CriarSessao(store);

        store.ReservarVenda(
            Dono, sessao.Id, sessao.Versao, out _);

        relogio.Agora +=
            RascunhosHttpAssistenteServico.Validade;

        Assert.NotNull(store.Obter(Dono, sessao.Id));

        store.ConcluirVenda(
            Dono,
            sessao.Id,
            sessao.Versao);

        store.LiberarVenda(sessao.Id);

        Assert.Null(store.Obter(Dono, sessao.Id));
    }

    private static SessaoRascunhoHttp CriarSessao(
        RascunhosHttpAssistenteServico store)
    {
        return store.GuardarInterpretacao(
            Dono,
            new InterpretacaoPedidoDto
            {
                Intencao = "registrar_venda",

                Itens = new()
                {
                    new()
                    {
                        Produto = "Demoágua",
                        Quantidade = 2,
                        TipoVenda = "troca"
                    }
                }
            },
            2,
            0)!;
    }
}