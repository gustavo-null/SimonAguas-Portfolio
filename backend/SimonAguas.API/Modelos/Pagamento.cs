namespace SimonAguas.API.Modelos;

public class Pagamento
{
    public int Id { get; set; }

    // Registros anteriores à migração permanecem sem identificação.
    [System.ComponentModel.DataAnnotations.MaxLength(255)]
    public string? ResponsavelId { get; internal set; }

    [System.ComponentModel.DataAnnotations.MaxLength(256)]
    public string? RegistradoPor { get; internal set; }
    public Guid IdSincronizacao { get; set; }
    public int VendaId { get; set; }
    public Venda Venda { get; set; } = null!;

    public decimal Valor { get; set; }
    public FormaPagamento FormaPagamento { get; set; }
    public DateTime DataPagamento { get; set; } = DateTime.UtcNow;
}
