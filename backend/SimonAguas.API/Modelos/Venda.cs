namespace SimonAguas.API.Modelos;

public class Venda
{
    public int Id { get; set; }

    // Registros anteriores à migração permanecem sem identificação.
    [System.ComponentModel.DataAnnotations.MaxLength(255)]
    public string? ResponsavelId { get; internal set; }

    [System.ComponentModel.DataAnnotations.MaxLength(256)]
    public string? RegistradoPor { get; internal set; }
    public Guid IdSincronizacao { get; set; }
    public int ClienteId { get; set; }
    public Cliente Cliente { get; set; } = null!;
    public DateTime DataVenda { get; set; } = DateTime.UtcNow;
    public bool Entrega { get; set; }
    // Vendas anteriores não têm uma confirmação de entrega conhecida.
    public bool EntregaAcompanhada { get; set; }
    [System.ComponentModel.DataAnnotations.ConcurrencyCheck]
    public DateTime? DataEntrega { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(256)]
    public string? EntreguePor { get; set; }
    public int VaziosDevolvidos { get; set; }
    public decimal ValorTotal { get; set; }
    public List<ItemVenda> Itens { get; set; } = new();
    public List<Pagamento> Pagamentos { get; set; } = new();
    public ContaReceber? ContaReceber { get; set; }
}
