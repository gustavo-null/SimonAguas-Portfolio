using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SimonAguas.API.Dados;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

// A linha global é compartilhada por todas as instâncias que usam o mesmo banco.
// Cada tentativa abre seu próprio contexto. Nenhuma transação permanece aberta
// durante a comunicação com a API externa.
internal sealed class ArmazenamentoConsumoGemini(
    IServiceScopeFactory escopos,
    ConfiguracaoGemini configuracao,
    TimeProvider relogio,
    TimeZoneInfo fusoCota)
{
    private const int MaximoTentativasConcorrencia = 8;

    public async Task ReservarAsync(CancellationToken cancellationToken)
    {
        for (var tentativa = 1; tentativa <= MaximoTentativasConcorrencia; tentativa++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var escopo = escopos.CreateAsyncScope();
            var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
            var registro = await banco.ConsumosGemini.SingleOrDefaultAsync(
                c => c.Id == ConsumoGemini.IdGlobal, cancellationToken)
                ?? throw EstadoInvalido();

            var agora = relogio.GetUtcNow();
            var estado = LerEstado(registro, agora);
            if (estado.RequisicoesHoje >= configuracao.LimiteRequisicoesPorDia)
                throw new InvalidOperationException("O limite diário do Assistente Simon foi atingido.");
            if (estado.Recentes.Count >= configuracao.LimiteRequisicoesPorMinuto)
                throw new InvalidOperationException("O assistente recebeu muitas solicitações. Aguarde alguns instantes e tente novamente.");

            estado.Recentes.Add(agora);
            registro.DiaCota = estado.Dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            registro.RequisicoesHoje = checked(estado.RequisicoesHoje + 1);
            registro.RequisicoesRecentesJson = JsonSerializer.Serialize(
                estado.Recentes.OrderBy(t => t).ToList());

            // O EF inclui a versão anterior no WHERE do UPDATE.
            // Se outro processo reservou uma cota primeiro, recarregamos e reavaliamos.
            registro.Versao = checked(registro.Versao + 1);

            try
            {
                await banco.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateConcurrencyException ex)
            {
                if (tentativa == MaximoTentativasConcorrencia)
                    throw new InvalidOperationException(
                        "Não foi possível reservar uma cota do Assistente Simon. Tente novamente.", ex);
            }
        }
    }

    // Compatibilidade com o método de consulta existente.
    // Consulta somente leitura: não consome cota nem atualiza a linha.
    public (int RequisicoesHoje, int RequisicoesRestantesHoje,
        int RequisicoesUltimoMinuto, int RequisicoesRestantesMinuto) Consultar()
    {
        using var escopo = escopos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<SimonAguasContexto>();
        var registro = banco.ConsumosGemini.AsNoTracking()
            .SingleOrDefault(c => c.Id == ConsumoGemini.IdGlobal)
            ?? throw EstadoInvalido();

        var estado = LerEstado(registro, relogio.GetUtcNow());
        return (estado.RequisicoesHoje,
            Math.Max(0, configuracao.LimiteRequisicoesPorDia - estado.RequisicoesHoje),
            estado.Recentes.Count,
            Math.Max(0, configuracao.LimiteRequisicoesPorMinuto - estado.Recentes.Count));
    }

    private Estado LerEstado(ConsumoGemini registro, DateTimeOffset agora)
    {
        if (!DateOnly.TryParseExact(registro.DiaCota, "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) ||
            registro.RequisicoesHoje < 0 || registro.Versao < 0 ||
            string.IsNullOrWhiteSpace(registro.RequisicoesRecentesJson))
            throw EstadoInvalido();

        List<DateTimeOffset> recentes;
        try
        {
            recentes = JsonSerializer.Deserialize<List<DateTimeOffset>>(
                registro.RequisicoesRecentesJson) ?? throw EstadoInvalido();
        }
        catch (JsonException ex)
        {
            throw EstadoInvalido(ex);
        }

        var diaAgora = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agora, fusoCota).DateTime);
        var quantidade = registro.RequisicoesHoje;
        if (diaAgora > dia)
        {
            dia = diaAgora;
            quantidade = 0;
        }

        // A janela de 60 s não reinicia quando vira o dia.
        // Datas futuras em caso de relógio atrasado permanecem contabilizadas.
        recentes.RemoveAll(t => agora - t >= TimeSpan.FromMinutes(1));
        return new Estado(dia, quantidade, recentes);
    }

    private static InvalidOperationException EstadoInvalido(Exception? causa = null) =>
        new("O controle persistente de consumo do Assistente Simon está indisponível ou inválido.", causa);

    private sealed record Estado(DateOnly Dia, int RequisicoesHoje, List<DateTimeOffset> Recentes);
}
