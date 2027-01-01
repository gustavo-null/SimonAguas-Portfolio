using Microsoft.Extensions.Options;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class ControladorConsumoGeminiTestes
{
    private static ControladorConsumoGemini CriarControlador(int limiteMinuto = 12,
        int limiteDia = 450, int simultaneas = 2)
    {
        return new ControladorConsumoGemini(Options.Create(new ConfiguracaoGemini
        {
            LimiteRequisicoesPorMinuto = limiteMinuto,
            LimiteRequisicoesPorDia = limiteDia,
            MaximoRequisicoesSimultaneas = simultaneas
        }));
    }

    [Fact]
    public void ConsumoInicial_DeveSerZero()
    {
        using var controlador = CriarControlador();
        var consumo = controlador.ConsultarConsumo();
        Assert.Equal(0, consumo.RequisicoesHoje);
        Assert.Equal(450, consumo.RequisicoesRestantesHoje);
        Assert.Equal(0, consumo.RequisicoesUltimoMinuto);
        Assert.Equal(12, consumo.RequisicoesRestantesMinuto);
    }

    [Fact]
    public async Task Requisicao_DeveIncrementarContadores()
    {
        using var controlador = CriarControlador();
        using var permissao = await controlador.AdquirirPermissaoAsync();
        var consumo = controlador.ConsultarConsumo();
        Assert.Equal(1, consumo.RequisicoesHoje);
        Assert.Equal(449, consumo.RequisicoesRestantesHoje);
        Assert.Equal(1, consumo.RequisicoesUltimoMinuto);
        Assert.Equal(11, consumo.RequisicoesRestantesMinuto);
    }

    [Fact]
    public async Task LimitePorMinuto_DeveBloquearExcesso()
    {
        using var controlador = CriarControlador(limiteMinuto: 2);
        for (int i = 0; i < 2; i++)
        {
            using var permissao = await controlador.AdquirirPermissaoAsync();
        }
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            using var permissao = await controlador.AdquirirPermissaoAsync();
        });
        var consumo = controlador.ConsultarConsumo();
        Assert.Equal(2, consumo.RequisicoesHoje);
        Assert.Equal(0, consumo.RequisicoesRestantesMinuto);
    }

    [Fact]
    public async Task LimiteDiario_DeveBloquearExcesso()
    {
        using var controlador = CriarControlador(limiteDia: 2);
        for (int i = 0; i < 2; i++)
        {
            using var permissao = await controlador.AdquirirPermissaoAsync();
        }
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            using var permissao = await controlador.AdquirirPermissaoAsync();
        });
        var consumo = controlador.ConsultarConsumo();
        Assert.Equal(2, consumo.RequisicoesHoje);
        Assert.Equal(0, consumo.RequisicoesRestantesHoje);
    }

    [Fact]
    public async Task LiberarPermissao_NaoDeveRestaurarCota()
    {
        using var controlador = CriarControlador();
        using (await controlador.AdquirirPermissaoAsync()) { }
        var consumo = controlador.ConsultarConsumo();
        Assert.Equal(1, consumo.RequisicoesHoje);
        Assert.Equal(449, consumo.RequisicoesRestantesHoje);
    }

    [Fact]
    public async Task LimiteSimultaneo_DeveAguardarLiberacao()
    {
        using var controlador = CriarControlador(simultaneas: 1);
        using var primeira = await controlador.AdquirirPermissaoAsync();
        using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var segundaTarefa = controlador.AdquirirPermissaoAsync(prazo.Token);
        Assert.False(segundaTarefa.IsCompleted);
        primeira.Dispose();
        using var segunda = await segundaTarefa;
        Assert.Equal(2, controlador.ConsultarConsumo().RequisicoesHoje);
    }

    [Fact]
    public async Task Cancelamento_NaoDeveConsumirCota()
    {
        using var controlador = CriarControlador();
        using var cancelamento = new CancellationTokenSource();
        cancelamento.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            using var permissao = await controlador.AdquirirPermissaoAsync(cancelamento.Token);
        });
        Assert.Equal(0, controlador.ConsultarConsumo().RequisicoesHoje);
    }

    [Fact]
    public async Task LiberarDuasVezes_NaoDeveDuplicarPermissao()
    {
        using var controlador = CriarControlador(simultaneas: 1);
        using var primeira = await controlador.AdquirirPermissaoAsync();
        primeira.Dispose();
        primeira.Dispose();
        using var segunda = await controlador.AdquirirPermissaoAsync();
        using var prazo = new CancellationTokenSource();
        var terceiraTarefa = controlador.AdquirirPermissaoAsync(prazo.Token);
        Assert.False(terceiraTarefa.IsCompleted);
        prazo.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            using var terceira = await terceiraTarefa;
        });
    }

    [Theory]
    [InlineData(0, 450, 2)]
    [InlineData(12, 0, 2)]
    [InlineData(12, 450, 0)]
    [InlineData(-1, 450, 2)]
    [InlineData(12, -1, 2)]
    [InlineData(12, 450, -1)]
    public void ConfiguracaoInvalida_DeveSerRejeitada(int limiteMinuto, int limiteDia, int simultaneas)
    {
        Assert.Throws<InvalidOperationException>(() => CriarControlador(limiteMinuto, limiteDia, simultaneas));
    }
}
