using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class ReservasConcorrentesAssistenteTestes
{
    private sealed class Relogio : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } =
            new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Agora;
    }

    private static SessaoRascunhoHttp Criar(
        RascunhosHttpAssistenteServico store, string dono = "dono") =>
        store.GuardarInterpretacao(dono, new InterpretacaoPedidoDto
        {
            Intencao = "registrar_venda"
        }, null, null)!;

    [Fact]
    public async Task CadastroEVendaConcorremPelaMesmaReserva()
    {
        var store = new RascunhosHttpAssistenteServico(new Relogio());
        var sessao = Criar(store);
        var resultados = await Task.WhenAll(Enumerable.Range(0, 32).Select(i =>
            Task.Run(() => i % 2 == 0
                ? store.ReservarCadastro("dono", sessao.Id, sessao.Versao, out _)
                : store.ReservarVenda("dono", sessao.Id, sessao.Versao, out _))));

        Assert.Single(resultados, r => r == ResultadoAlteracaoRascunho.Ok);
        Assert.Equal(31, resultados.Count(r => r == ResultadoAlteracaoRascunho.Conflito));
        store.LiberarCadastro(sessao.Id);
        Assert.Equal(ResultadoAlteracaoRascunho.Ok,
            store.ReservarVenda("dono", sessao.Id, sessao.Versao, out _));
        store.LiberarVenda(sessao.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReservaBloqueiaEdicaoDescarteEOutroTipoDeOperacao(bool cadastro)
    {
        var store = new RascunhosHttpAssistenteServico(new Relogio());
        var sessao = Criar(store);
        var resultado = cadastro
            ? store.ReservarCadastro("dono", sessao.Id, sessao.Versao, out _)
            : store.ReservarVenda("dono", sessao.Id, sessao.Versao, out _);
        Assert.Equal(ResultadoAlteracaoRascunho.Ok, resultado);

        Assert.Equal(ResultadoAlteracaoRascunho.Conflito,
            store.Atualizar("dono", sessao, out _));
        Assert.Equal(ResultadoAlteracaoRascunho.Conflito,
            store.Descartar("dono", sessao.Id, sessao.Versao));
        var outra = cadastro
            ? store.ReservarVenda("dono", sessao.Id, sessao.Versao, out _)
            : store.ReservarCadastro("dono", sessao.Id, sessao.Versao, out _);
        Assert.Equal(ResultadoAlteracaoRascunho.Conflito, outra);
        Assert.Equal(ResultadoAlteracaoRascunho.Ausente,
            store.ReservarVenda("outro", sessao.Id, sessao.Versao, out _));
        Assert.Null(store.Obter("outro", sessao.Id));

        // Outro rascunho não fica bloqueado pela reserva deste.
        var segunda = Criar(store);
        Assert.Equal(ResultadoAlteracaoRascunho.Ok,
            store.ReservarVenda("dono", segunda.Id, segunda.Versao, out _));
        store.LiberarVenda(segunda.Id);

        if (cadastro) store.LiberarCadastro(sessao.Id);
        else store.LiberarVenda(sessao.Id);
        Assert.Equal(ResultadoAlteracaoRascunho.Ok,
            store.Atualizar("dono", sessao, out _));
    }

    [Fact]
    public void FinalizarCadastroInvalidaVersaoAnteriorTambemParaVenda()
    {
        var store = new RascunhosHttpAssistenteServico(new Relogio());
        var sessao = Criar(store);
        Assert.Equal(ResultadoAlteracaoRascunho.Ok,
            store.ReservarCadastro("dono", sessao.Id, sessao.Versao, out var reservada));
        var concluida = store.ConcluirCadastro("dono", reservada!);
        store.LiberarCadastro(sessao.Id);

        Assert.Equal(sessao.Versao + 1, concluida.Versao);
        Assert.Equal(ResultadoAlteracaoRascunho.Conflito,
            store.ReservarVenda("dono", sessao.Id, sessao.Versao, out _));
        Assert.Equal(ResultadoAlteracaoRascunho.Ok,
            store.ReservarVenda("dono", sessao.Id, concluida.Versao, out _));
        store.LiberarVenda(sessao.Id);
    }

    [Fact]
    public void FinalizarVendaInutilizaRascunhoParaAmbasOperacoes()
    {
        var store = new RascunhosHttpAssistenteServico(new Relogio());
        var sessao = Criar(store);
        Assert.Equal(ResultadoAlteracaoRascunho.Ok,
            store.ReservarVenda("dono", sessao.Id, sessao.Versao, out _));
        store.ConcluirVenda("dono", sessao.Id, sessao.Versao);
        store.LiberarVenda(sessao.Id);

        Assert.Null(store.Obter("dono", sessao.Id));
        Assert.Equal(ResultadoAlteracaoRascunho.Ausente,
            store.ReservarCadastro("dono", sessao.Id, sessao.Versao, out _));
        Assert.Equal(ResultadoAlteracaoRascunho.Ausente,
            store.ReservarVenda("dono", sessao.Id, sessao.Versao, out _));
    }

    [Fact]
    public void ExpirarDuranteReservaNaoApagaOperacaoEmAndamento()
    {
        var relogio = new Relogio();
        var store = new RascunhosHttpAssistenteServico(relogio);
        var sessao = Criar(store);
        Assert.Equal(ResultadoAlteracaoRascunho.Ok,
            store.ReservarVenda("dono", sessao.Id, sessao.Versao, out _));
        relogio.Agora += RascunhosHttpAssistenteServico.Validade;

        Assert.Equal(ResultadoAlteracaoRascunho.Conflito,
            store.ReservarCadastro("dono", sessao.Id, sessao.Versao, out _));
        store.ConcluirVenda("dono", sessao.Id, sessao.Versao);
        store.LiberarVenda(sessao.Id);
        Assert.Null(store.Obter("dono", sessao.Id));
    }

    [Fact]
    public void ReservaExpiradaLiberadaSemConclusaoNaoPodeSerReaberta()
    {
        var relogio = new Relogio();
        var store = new RascunhosHttpAssistenteServico(relogio);
        var sessao = Criar(store);
        Assert.Equal(ResultadoAlteracaoRascunho.Ok,
            store.ReservarCadastro("dono", sessao.Id, sessao.Versao, out _));

        relogio.Agora += RascunhosHttpAssistenteServico.Validade;
        store.LiberarCadastro(sessao.Id);
        Assert.Null(store.Obter("dono", sessao.Id));
        Assert.Equal(ResultadoAlteracaoRascunho.Ausente,
            store.ReservarVenda("dono", sessao.Id, sessao.Versao, out _));
    }
}
