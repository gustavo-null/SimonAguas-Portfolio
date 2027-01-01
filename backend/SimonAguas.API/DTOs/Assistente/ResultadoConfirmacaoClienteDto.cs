namespace SimonAguas.API.DTOs.Assistente;

// Confirmação somente para a prévia atual. Não autoriza escrita comercial.
public sealed record ResultadoConfirmacaoClienteDto(
    string Situacao,
    string Mensagem,
    ClienteConfirmadoDto? Cliente);

public sealed record ClienteConfirmadoDto(
    int Id,
    string Nome,
    string? Endereco,
    string? PontoReferencia)
{
    // Preenchido apenas após confirmação explícita do novo cadastro.
    public bool? EntregaConfirmada { get; init; }
}
