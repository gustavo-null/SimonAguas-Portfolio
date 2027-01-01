namespace SimonAguas.API.DTOs.Despesas;

public class DespesaDto
{
    public int Id { get; set; }
    public string? RegistradoPor { get; set; }
    public Guid IdSincronizacao { get; set; }
    public int CategoriaDespesaId { get; set; }
    public string NomeCategoria { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public decimal Valor { get; set; }
    public DateTime DataDespesa { get; set; }
}
