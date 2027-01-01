using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SimonAguas.API.Dados;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class PersistenciaConsumoGeminiTestes
{
    [Fact]
    public async Task InjecaoDeDependencias_DeveGravarNoBanco()
    {
        using var ambiente = new Ambiente();
        var controlador = ambiente.Servicos.GetRequiredService<ControladorConsumoGemini>();
        await ConsumirAsync(controlador);
        await ConsumirAsync(controlador);

        using var escopo = ambiente.Servicos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
        var registro = await banco.ConsumosGemini.SingleAsync();
        Assert.Equal(2, registro.RequisicoesHoje);
        Assert.Equal(2L, registro.Versao);
        Assert.Equal("2026-12-28", registro.DiaCota);
    }

    [Fact]
    public async Task NovoControlador_DevePreservarLimiteDiario()
    {
        using var ambiente = new Ambiente(limiteDia: 1);
        using (var primeiro = ambiente.NovoControlador())
            await ConsumirAsync(primeiro);

        using var segundo = ambiente.NovoControlador();
        var erro = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ConsumirAsync(segundo));
        Assert.Contains("limite diário", erro.Message);
        Assert.Equal(1, segundo.ConsultarConsumo().RequisicoesHoje);
    }

    [Fact]
    public async Task NovoControlador_DevePreservarJanelaDeUmMinuto()
    {
        using var ambiente = new Ambiente(limiteMinuto: 1);
        using (var primeiro = ambiente.NovoControlador())
            await ConsumirAsync(primeiro);

        using var segundo = ambiente.NovoControlador();
        ambiente.Relogio.Avancar(TimeSpan.FromSeconds(59));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ConsumirAsync(segundo));
        ambiente.Relogio.Avancar(TimeSpan.FromSeconds(1));
        await ConsumirAsync(segundo);
        Assert.Equal(1, segundo.ConsultarConsumo().RequisicoesUltimoMinuto);
    }

    [Fact]
    public async Task ViradaDoDia_DeveRenovarCotaDiariaSemApagarJanela()
    {
        using var ambiente = new Ambiente(limiteMinuto: 1, limiteDia: 1);
        using var controlador = ambiente.NovoControlador();
        await ConsumirAsync(controlador);
        ambiente.Relogio.Avancar(TimeSpan.FromSeconds(10));

        var consumo = controlador.ConsultarConsumo();
        Assert.Equal(0, consumo.RequisicoesHoje);
        Assert.Equal(1, consumo.RequisicoesUltimoMinuto);
        await Assert.ThrowsAsync<InvalidOperationException>(() => ConsumirAsync(controlador));

        ambiente.Relogio.Avancar(TimeSpan.FromSeconds(50));
        await ConsumirAsync(controlador);
        Assert.Equal(1, controlador.ConsultarConsumo().RequisicoesHoje);
    }

    [Fact]
    public async Task ConsultarConsumo_NaoDeveReservarCota()
    {
        using var ambiente = new Ambiente();
        using var controlador = ambiente.NovoControlador();
        await ConsumirAsync(controlador);
        controlador.ConsultarConsumo();
        controlador.ConsultarConsumo();

        using var escopo = ambiente.Servicos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
        var registro = await banco.ConsumosGemini.SingleAsync();
        Assert.Equal(1, registro.RequisicoesHoje);
        Assert.Equal(1L, registro.Versao);
    }

    [Fact]
    public async Task RegistroAusente_DeveBloquearEmVezDeReiniciarContador()
    {
        using var ambiente = new Ambiente();
        using var escopo = ambiente.Servicos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
        banco.ConsumosGemini.Remove(await banco.ConsumosGemini.SingleAsync());
        await banco.SaveChangesAsync();

        using var controlador = ambiente.NovoControlador();
        await Assert.ThrowsAsync<InvalidOperationException>(() => ConsumirAsync(controlador));
        Assert.Throws<InvalidOperationException>(() => { controlador.ConsultarConsumo(); });
    }

    [Fact]
    public async Task EstadoInvalido_DeveBloquearRequisicao()
    {
        using var ambiente = new Ambiente();
        using var escopo = ambiente.Servicos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
        var registro = await banco.ConsumosGemini.SingleAsync();
        registro.RequisicoesRecentesJson = "null";
        await banco.SaveChangesAsync();

        using var controlador = ambiente.NovoControlador();
        await Assert.ThrowsAsync<InvalidOperationException>(() => ConsumirAsync(controlador));
    }

    [Fact]
    public async Task ControladoresSimultaneos_NaoDevemExcederLimiteCompartilhado()
    {
        using var ambiente = new Ambiente(limiteMinuto: 2);
        var controladores = Enumerable.Range(0, 8)
            .Select(_ => ambiente.NovoControlador()).ToArray();

        try
        {
            var resultados = await Task.WhenAll(controladores.Select(controlador =>
                Task.Run(async () =>
                {
                    try
                    {
                        await ConsumirAsync(controlador);
                        return true;
                    }
                    catch (InvalidOperationException ex)
                    {
                        Assert.Contains("muitas solicitações", ex.Message);
                        return false;
                    }
                })));

            Assert.Equal(2, resultados.Count(r => r));
            Assert.Equal(2, controladores[0].ConsultarConsumo().RequisicoesHoje);
        }
        finally
        {
            foreach (var controlador in controladores)
                controlador.Dispose();
        }
    }

    [Fact]
    public async Task Versao_DeveImpedirSobrescritaDeReservaConcorrente()
    {
        using var ambiente = new Ambiente();
        using var escopo1 = ambiente.Servicos.CreateScope();
        using var escopo2 = ambiente.Servicos.CreateScope();
        var banco1 = escopo1.ServiceProvider.GetRequiredService<SimonAguasContexto>();
        var banco2 = escopo2.ServiceProvider.GetRequiredService<SimonAguasContexto>();
        var registro1 = await banco1.ConsumosGemini.SingleAsync();
        var registro2 = await banco2.ConsumosGemini.SingleAsync();

        registro1.Versao++;
        registro1.RequisicoesHoje++;
        await banco1.SaveChangesAsync();

        registro2.Versao++;
        registro2.RequisicoesHoje++;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => banco2.SaveChangesAsync());
    }

    private static async Task ConsumirAsync(ControladorConsumoGemini controlador)
    {
        using var permissao = await controlador.AdquirirPermissaoAsync();
    }

    private sealed class Ambiente : IDisposable
    {
        public RelogioFake Relogio { get; } = new();
        public ServiceProvider Servicos { get; }

        public Ambiente(int limiteMinuto = 12, int limiteDia = 450)
        {
            var servicos = new ServiceCollection();
            var nomeBanco = Guid.NewGuid().ToString();
            servicos.AddDbContext<SimonAguasContexto>(o => o.UseInMemoryDatabase(nomeBanco));
            servicos.AddSingleton<TimeProvider>(Relogio);
            servicos.Configure<ConfiguracaoGemini>(c =>
            {
                c.LimiteRequisicoesPorMinuto = limiteMinuto;
                c.LimiteRequisicoesPorDia = limiteDia;
                c.MaximoRequisicoesSimultaneas = 2;
            });
            servicos.AddSingleton<ControladorConsumoGemini>();
            Servicos = servicos.BuildServiceProvider();

            using var escopo = Servicos.CreateScope();
            var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
            banco.Database.EnsureCreated();
        }

        public ControladorConsumoGemini NovoControlador() => new(
            Servicos.GetRequiredService<IOptions<ConfiguracaoGemini>>(),
            Relogio, Servicos.GetRequiredService<IServiceScopeFactory>());

        public void Dispose() => Servicos.Dispose();
    }

    private sealed class RelogioFake : TimeProvider
    {
        // 28/12 às 23:59:50 no horário do Pacífico.
        private DateTimeOffset _agora = new(2026, 12, 29, 7, 59, 50, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _agora;
        public void Avancar(TimeSpan intervalo) => _agora += intervalo;
    }
}
