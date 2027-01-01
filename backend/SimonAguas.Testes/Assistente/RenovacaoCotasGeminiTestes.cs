using Microsoft.Extensions.Options;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class RenovacaoCotasGeminiTestes
{
    private static ControladorConsumoGemini CriarControlador(
        RelogioFake relogio,
        int limiteMinuto = 12,
        int limiteDia = 450)
    {
        return new ControladorConsumoGemini(
            Options.Create(new ConfiguracaoGemini
            {
                LimiteRequisicoesPorMinuto = limiteMinuto,
                LimiteRequisicoesPorDia = limiteDia,
                MaximoRequisicoesSimultaneas = 2
            }),
            relogio);
    }

    private static async Task ConsumirAsync(
        ControladorConsumoGemini controlador)
    {
        using var permissao = await controlador.AdquirirPermissaoAsync();
    }

    [Fact]
    public async Task JanelaDeUmMinuto_DeveLiberarCotaApos60Segundos()
    {
        var relogio = new RelogioFake(
            new DateTimeOffset(2026, 12, 29, 18, 0, 0, TimeSpan.Zero));

        using var controlador = CriarControlador(relogio, limiteMinuto: 1);

        await ConsumirAsync(controlador);

        relogio.Avancar(TimeSpan.FromSeconds(59));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ConsumirAsync(controlador));

        Assert.Equal(0, controlador.ConsultarConsumo().RequisicoesRestantesMinuto);

        relogio.Avancar(TimeSpan.FromSeconds(1));

        Assert.Equal(1, controlador.ConsultarConsumo().RequisicoesRestantesMinuto);
        Assert.Equal(1, controlador.ConsultarConsumo().RequisicoesHoje);

        await ConsumirAsync(controlador);

        Assert.Equal(2, controlador.ConsultarConsumo().RequisicoesHoje);
    }

    [Fact]
    public async Task JanelaMovel_DeveExpirarRequisicoesIndividualmente()
    {
        var relogio = new RelogioFake(
            new DateTimeOffset(2026, 12, 29, 18, 0, 0, TimeSpan.Zero));

        using var controlador = CriarControlador(relogio, limiteMinuto: 2);

        await ConsumirAsync(controlador);
        relogio.Avancar(TimeSpan.FromSeconds(30));
        await ConsumirAsync(controlador);

        relogio.Avancar(TimeSpan.FromSeconds(30));

        var consumo = controlador.ConsultarConsumo();
        Assert.Equal(1, consumo.RequisicoesUltimoMinuto);
        Assert.Equal(1, consumo.RequisicoesRestantesMinuto);
        Assert.Equal(2, consumo.RequisicoesHoje);

        relogio.Avancar(TimeSpan.FromSeconds(30));

        consumo = controlador.ConsultarConsumo();
        Assert.Equal(0, consumo.RequisicoesUltimoMinuto);
        Assert.Equal(2, consumo.RequisicoesRestantesMinuto);
        Assert.Equal(2, consumo.RequisicoesHoje);
    }

    [Fact]
    public async Task MeiaNoiteNoPacifico_DeveRenovarDiaSemZerarJanelaMovel()
    {
        // 23:59:50 de 29/12 no Pacífico (UTC-8 no inverno).
        var relogio = new RelogioFake(
            new DateTimeOffset(2026, 12, 30, 7, 59, 50, TimeSpan.Zero));

        using var controlador = CriarControlador(
            relogio, limiteMinuto: 1, limiteDia: 1);

        await ConsumirAsync(controlador);

        Assert.Equal(0, controlador.ConsultarConsumo().RequisicoesRestantesHoje);

        relogio.Avancar(TimeSpan.FromSeconds(10));

        var consumo = controlador.ConsultarConsumo();
        Assert.Equal(0, consumo.RequisicoesHoje);
        Assert.Equal(1, consumo.RequisicoesRestantesHoje);
        Assert.Equal(1, consumo.RequisicoesUltimoMinuto);

        // Virou o dia, mas ainda não passou um minuto desde a requisição.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ConsumirAsync(controlador));

        relogio.Avancar(TimeSpan.FromSeconds(50));
        await ConsumirAsync(controlador);

        Assert.Equal(1, controlador.ConsultarConsumo().RequisicoesHoje);
        Assert.Equal(0, controlador.ConsultarConsumo().RequisicoesRestantesHoje);
    }

    [Fact]
    public async Task MeiaNoiteUtc_NaoDeveRenovarCotaDoPacifico()
    {
        var relogio = new RelogioFake(
            new DateTimeOffset(2026, 12, 29, 23, 59, 50, TimeSpan.Zero));

        using var controlador = CriarControlador(relogio, limiteDia: 1);

        await ConsumirAsync(controlador);
        relogio.Avancar(TimeSpan.FromSeconds(60));

        var consumo = controlador.ConsultarConsumo();
        Assert.Equal(1, consumo.RequisicoesHoje);
        Assert.Equal(0, consumo.RequisicoesRestantesHoje);
        Assert.Equal(0, consumo.RequisicoesUltimoMinuto);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ConsumirAsync(controlador));
    }

    private sealed class RelogioFake : TimeProvider
    {
        private DateTimeOffset _agora;

        public RelogioFake(DateTimeOffset agora)
        {
            _agora = agora;
        }

        public override DateTimeOffset GetUtcNow() => _agora;

        public void Avancar(TimeSpan intervalo)
        {
            _agora = _agora.Add(intervalo);
        }
    }
}
