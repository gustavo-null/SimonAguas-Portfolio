namespace SimonAguas.API.Modelos;

public class MovimentacaoEstoque
{
    public int Id { get; set; }

    // Registros anteriores à migração permanecem sem identificação.
    [System.ComponentModel.DataAnnotations.MaxLength(255)]
    public string? ResponsavelId { get; internal set; }

    [System.ComponentModel.DataAnnotations.MaxLength(256)]
    public string? RegistradoPor { get; internal set; }
    public Guid IdSincronizacao { get; set; }
    public int ProdutoId { get; set; }
    public Produto Produto { get; set; } = null!;

    public int? ItemVendaId { get; set; }
    public ItemVenda? ItemVenda { get; set; }

    public int? DespesaId { get; set; }
    public Despesa? Despesa { get; set; }

    public TipoMovimentacao Tipo { get; set; }
    public int Quantidade { get; set; }
    public decimal? CustoUnitario { get; set; }
    public DateTime DataMovimentacao { get; set; } = DateTime.UtcNow;
}
