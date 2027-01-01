namespace SimonAguas.API.Modelos;

// Estado compartilhado da cota interna da API, sem dados de clientes.
public sealed class ConsumoGemini
{
    public const int IdGlobal = 1;

    public int Id { get; set; } = IdGlobal;

    // Data da cota no formato yyyy-MM-dd, no fuso do Pacífico.
    public string DiaCota { get; set; } = "0001-01-01";

    public int RequisicoesHoje { get; set; }

    // Lista JSON contendo somente os horários UTC das requisições recentes.
    public string RequisicoesRecentesJson { get; set; } = "[]";

    // Token de concorrência otimista, incrementado a cada alteração do estado.
    public long Versao { get; set; }
}
