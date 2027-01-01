namespace SimonAguas.API.DTOs.Vendas;

public class ItemVendaDto
{
    public int ProdutoId { get; set; }
    public string NomeProduto { get; set; } = string.Empty;
    public string Modalidade { get; set; } = string.Empty;
    public int Quantidade { get; set; }
    public decimal PrecoUnitario { get; set; }
    public decimal Subtotal { get; set; }

    public decimal AdicionalUnitario { get; set; }
    public decimal TotalAdicional => AdicionalUnitario * Quantidade;
    public decimal PrecoBase => PrecoUnitario - AdicionalUnitario;
    // Nulo = sem informação. Nunca presumir aviso ou recusa.
    public bool? AvisoRegistrado { get; set; }
    public bool? RecusouCompra { get; set; }
}
