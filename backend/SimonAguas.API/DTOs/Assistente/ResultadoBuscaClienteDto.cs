namespace SimonAguas.API.DTOs.Assistente;

// Resultado interno de uma busca, não uma autorização para vincular uma venda.
public sealed record ResultadoBuscaClienteDto(
    string Situacao,
    string Mensagem,
    IReadOnlyList<CandidatoClienteDto> Candidatos,
    int TotalCandidatos)
{
    public bool RequerConfirmacao => true;
}

public sealed record CandidatoClienteDto(
    int Id,
    string Nome,
    string? TelefoneMascarado,
    bool Ativo,
    string Correspondencia);
