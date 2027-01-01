namespace SimonAguas.API.Modelos;

public class ContaReceber
{
    public int Id { get; set; }
    public Guid IdSincronizacao { get; set; }
    public int VendaId { get; set; }
    public Venda Venda { get; set; } = null!;

    public TipoPendencia TipoPendencia { get; set; }
    public DateTime? DataVencimento { get; set; }
}