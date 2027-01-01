namespace SimonAguas.API.DTOs.Estoque;

public class ResumoEstoqueDto
{
    public int ProdutoId { get; set; }
    public string NomeProduto { get; set; } = string.Empty;
    public DateOnly DataInicio { get; set; }
    public DateOnly DataFim { get; set; }
    public int TotalEntradas { get; set; }
    public int TotalSaidas { get; set; }
    public int Variacao { get; set; }
    public decimal CustoTotalEntradas { get; set; }
}