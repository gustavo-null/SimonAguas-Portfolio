namespace SimonAguas.API.DTOs.Estoque;

public class MovimentacaoEstoqueDto
{
    public int Id { get; set; }
    public string? RegistradoPor { get; set; }
    public Guid IdSincronizacao { get; set; }
    public int ProdutoId { get; set; }
    public string NomeProduto { get; set; } = string.Empty;
    public string Tipo { get; set; } = string.Empty;
    public int Quantidade { get; set; }
    public decimal? CustoUnitario { get; set; }
    public decimal? CustoTotal { get; set; }
    public DateTime DataMovimentacao { get; set; }
    public int? ItemVendaId { get; set; }
    public int? DespesaId { get; set; }
}
