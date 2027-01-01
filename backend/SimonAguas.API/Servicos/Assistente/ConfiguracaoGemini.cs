
namespace SimonAguas.API.Servicos.Assistente;

public sealed class ConfiguracaoGemini
{
    public const string Secao = "Gemini";

    public string ApiKey { get; set; } = string.Empty;

    public string Modelo { get; set; } = string.Empty;

    public int MaximoTokensSaida { get; set; } = 2048;

    public int TempoLimiteSegundos { get; set; } = 30;

    public int MaximoTentativas { get; set; } = 3;

    public int IntervaloInicialMilissegundos { get; set; } = 1000;

    public int IntervaloMaximoMilissegundos { get; set; } = 10000;

    public int LimiteRequisicoesPorMinuto { get; set; } = 12;

    public int LimiteRequisicoesPorDia { get; set; } = 450;

    public int MaximoRequisicoesSimultaneas { get; set; } = 2;
}
