namespace SimonAguas.API.Servicos;

internal static class DataOperacao
{
    // datetime(6) guarda microssegundos. O relógio do .NET também tem décimos de microssegundo.
    public static DateTime Normalizar(DateTimeOffset? data)
    {
        var utc = data?.UtcDateTime ?? DateTime.UtcNow;
        return new DateTime(utc.Ticks - utc.Ticks % 10, DateTimeKind.Utc);
    }

    // Sem data enviada, o servidor escolheu o horário no primeiro registro.
    public static bool Diverge(DateTime anterior, DateTimeOffset? enviada) =>
        enviada.HasValue && anterior.Ticks / 10 != enviada.Value.UtcDateTime.Ticks / 10;
}
