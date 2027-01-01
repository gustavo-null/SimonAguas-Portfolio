using SimonAguas.API.Servicos.Assistente;
using SimonAguas.API.Modelos;
using SimonAguas.API.DTOs.Assistente;
using System.Text.Json;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class QuitacoesHttpAssistenteTestes
{
    private sealed class Relogio : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } =
            new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Agora;
    }

    private static DadosQuitacaoHttpAssistente Dados(int contaId = 10) => new(
        2, "João Teste", contaId, Guid.NewGuid(), 22, 18m, FormaPagamento.Pix);

    [Fact]
    public void CriaRevisaoComChaveNovaEValidade()
    {
        var relogio = new Relogio();
        using var store = new QuitacoesHttpAssistenteServico(relogio);
        var dados = Dados();
        var revisao = Assert.IsType<RevisaoQuitacaoHttpAssistente>(
            store.Criar("usuario", dados));

        Assert.NotEqual(Guid.Empty, revisao.Id);
        Assert.Equal(1L, revisao.Versao);
        Assert.Equal(relogio.Agora.Add(QuitacoesHttpAssistenteServico.Validade),
            revisao.ExpiraEm);
        Assert.Equal(dados, revisao.Dados);
        Assert.Equal(revisao, store.Obter("usuario", revisao.Id));
    }

    [Fact]
    public void OutroUsuarioNaoPodeObterConsumirOuDescartar()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var revisao = store.Criar("dono", Dados())!;

        Assert.Null(store.Obter("outro", revisao.Id));
        Assert.Equal(ResultadoConsumoQuitacao.Ausente,
            store.Consumir("outro", revisao.Id, revisao.Versao, out var alheia));
        Assert.Null(alheia);
        Assert.Equal(ResultadoConsumoQuitacao.Ausente,
            store.Descartar("outro", revisao.Id, revisao.Versao));
        Assert.Equal(revisao, store.Obter("dono", revisao.Id));
    }

    [Fact]
    public void VersaoIncorretaNaoConsomeRevisao()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var revisao = store.Criar("dono", Dados())!;

        Assert.Equal(ResultadoConsumoQuitacao.Conflito,
            store.Consumir("dono", revisao.Id, revisao.Versao + 1, out var invalida));
        Assert.Null(invalida);
        Assert.Equal(ResultadoConsumoQuitacao.Conflito,
            store.Descartar("dono", revisao.Id, 0));
        Assert.Equal(revisao, store.Obter("dono", revisao.Id));
    }

    [Fact]
    public void ConsomeUmaUnicaVez()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var revisao = store.Criar("dono", Dados())!;

        Assert.Equal(ResultadoConsumoQuitacao.Ok,
            store.Consumir("dono", revisao.Id, revisao.Versao, out var obtida));
        Assert.Equal(revisao, obtida);
        Assert.Equal(ResultadoConsumoQuitacao.Ausente,
            store.Consumir("dono", revisao.Id, revisao.Versao, out var repetida));
        Assert.Null(repetida);
    }

    [Fact]
    public async Task ConsumoConcorrenteTemExatamenteUmVencedor()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var revisao = store.Criar("dono", Dados())!;

        var resultados = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(indice => Task.Run(() =>
                store.Consumir("dono", revisao.Id, revisao.Versao, out _))));

        Assert.Single(resultados, r => r == ResultadoConsumoQuitacao.Ok);
        Assert.Equal(19, resultados.Count(r => r == ResultadoConsumoQuitacao.Ausente));
    }

    [Fact]
    public void RevisaoExpiradaNaoPodeSerUsada()
    {
        var relogio = new Relogio();
        using var store = new QuitacoesHttpAssistenteServico(relogio);
        var revisao = store.Criar("dono", Dados())!;

        relogio.Agora += QuitacoesHttpAssistenteServico.Validade;
        Assert.Null(store.Obter("dono", revisao.Id));
        Assert.Equal(ResultadoConsumoQuitacao.Ausente,
            store.Consumir("dono", revisao.Id, revisao.Versao, out _));
    }

    [Fact]
    public void NovaRevisaoInvalidaAnteriorSemReusarChave()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var dados = Dados();
        var anterior = store.Criar("dono", dados)!;
        var nova = store.Criar("dono", dados with { FormaPagamento = FormaPagamento.Dinheiro })!;

        Assert.NotEqual(anterior.Id, nova.Id);
        Assert.Null(store.Obter("dono", anterior.Id));
        Assert.Equal(ResultadoConsumoQuitacao.Ausente,
            store.Consumir("dono", anterior.Id, anterior.Versao, out _));
        Assert.Equal(FormaPagamento.Dinheiro, nova.Dados.FormaPagamento);
    }

    [Fact]
    public void NovaRevisaoNaoInvalidaRevisaoDeOutroUsuario()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var dados = Dados();
        var a = store.Criar("a", dados)!;
        var b = store.Criar("b", dados)!;
        Assert.Equal(a, store.Obter("a", a.Id));
        Assert.Equal(b, store.Obter("b", b.Id));
        Assert.NotEqual(a.Id, b.Id);
    }

    [Fact]
    public void DescarteLiberaVagaSemGravar()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var revisoes = Enumerable.Range(1, QuitacoesHttpAssistenteServico.MaximoPorUsuario)
            .Select(i => store.Criar("dono", Dados(i))!).ToArray();

        Assert.Null(store.Criar("dono", Dados(100)));
        Assert.Equal(ResultadoConsumoQuitacao.Ok,
            store.Descartar("dono", revisoes[0].Id, revisoes[0].Versao));
        Assert.NotNull(store.Criar("dono", Dados(100)));
    }

    [Fact]
    public void LimiteGlobalEExpiracao()
    {
        var relogio = new Relogio();
        using var store = new QuitacoesHttpAssistenteServico(relogio);

        for (var i = 0; i < QuitacoesHttpAssistenteServico.MaximoGlobal; i++)
            Assert.NotNull(store.Criar($"usuario-{i}", Dados(i + 1)));

        Assert.Null(store.Criar("mais-um", Dados(100)));
        relogio.Agora += QuitacoesHttpAssistenteServico.Validade;
        Assert.NotNull(store.Criar("mais-um", Dados(100)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(0.001)]
    [InlineData(10000000000)]
    public void BloqueiaSaldoInvalido(double saldo)
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        var dados = Dados() with { SaldoPendente = (decimal)saldo };
        Assert.Throws<ArgumentException>(() => store.Criar("dono", dados));
    }

    [Fact]
    public void BloqueiaFormaDePagamentoInvalida()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        Assert.Throws<ArgumentException>(() =>
            store.Criar("dono", Dados() with { FormaPagamento = (FormaPagamento)99 }));
    }

    [Fact]
    public void BloqueiaContaSemChaveDeSincronizacao()
    {
        using var store = new QuitacoesHttpAssistenteServico(new Relogio());
        Assert.Throws<ArgumentException>(() =>
            store.Criar("dono", Dados() with { ContaIdSincronizacao = Guid.Empty }));
    }

    [Theory]
    [InlineData("valorRecebido")]
    [InlineData("formaPagamento")]
    [InlineData("clienteId")]
    [InlineData("contaId")]
    [InlineData("idSincronizacao")]
    [InlineData("pedido")]
    public void ContratoDeConfirmacaoNaoAceitaAlteracaoDosDados(string campo)
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["QuitacaoId"] = Guid.NewGuid(),
            ["Versao"] = 1,
            ["Confirmado"] = true,
            [campo] = 123
        });

        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<ConfirmarQuitacaoHttpDto>(
                json, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    [Fact]
    public void ConfirmacaoSemDeclaracaoExplicitaComecaFalsa()
    {
        Assert.False(new ConfirmarQuitacaoHttpDto().Confirmado);
        Assert.False(new PrepararQuitacaoHttpDto().Recebido);
        Assert.False(new ConsultarContasQuitacaoHttpDto().ClienteConfirmado);
    }
}
