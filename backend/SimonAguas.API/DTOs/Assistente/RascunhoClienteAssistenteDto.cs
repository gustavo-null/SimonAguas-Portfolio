namespace SimonAguas.API.DTOs.Assistente;

// Dados propostos para revisão local, sem criação de entidade Cliente.
public sealed record RascunhoClienteAssistenteDto(
    string? Nome, string? Telefone, string? Endereco, string? PontoReferencia,
    bool? Entrega);

public sealed record RevisaoCadastroClienteAssistenteDto(
    RascunhoClienteAssistenteDto Dados,
    ResultadoBuscaClienteDto? Busca,
    int CadastrosComMesmoEndereco,
    IReadOnlyList<string> Pendencias,
    IReadOnlyList<string> Avisos)
{
    public bool RevisaoCompleta => Pendencias.Count == 0;
    public bool PodeCadastrar => false;
}
