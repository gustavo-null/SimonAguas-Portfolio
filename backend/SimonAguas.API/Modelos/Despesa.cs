namespace SimonAguas.API.Modelos;

public class Despesa
{
    public int Id { get; set; }

    // Registros anteriores à migração permanecem sem identificação.
    [System.ComponentModel.DataAnnotations.MaxLength(255)]
    public string? ResponsavelId { get; internal set; }

    [System.ComponentModel.DataAnnotations.MaxLength(256)]
    public string? RegistradoPor { get; internal set; }
    public Guid IdSincronizacao { get; set; }
    public int CategoriaDespesaId { get; set; }
    public CategoriaDespesa CategoriaDespesa { get; set; } = null!;

    public string? Descricao { get; set; }
    public decimal Valor { get; set; }
    public DateTime DataDespesa { get; set; } = DateTime.UtcNow;
}
