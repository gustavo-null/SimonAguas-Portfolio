namespace SimonAguas.API.DTOs.Produtos;

public class ProdutoDto
{
    public int Id { get; set; }
    public Guid IdSincronizacao { get; set; }
    public string Nome { get; set; } = string.Empty;
    public decimal PrecoTroca { get; set; }
    public decimal? PrecoCompleto { get; set; }
    public bool ControlaEstoque { get; set; }
    public bool Ativo { get; set; }

    public decimal AdicionalTransferencia { get; set; } = 1m;
}
