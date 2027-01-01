using Microsoft.EntityFrameworkCore;

namespace SimonAguas.API.Modelos;

public class ItemVenda
{
    public int Id { get; set; }
    public Guid IdSincronizacao { get; set; }

    public int VendaId { get; set; }
    public Venda Venda { get; set; } = null!;

    public int ProdutoId { get; set; }
    public Produto Produto { get; set; } = null!;

    public ModalidadeVenda Modalidade { get; set; }
    public int Quantidade { get; set; }
    public decimal PrecoUnitario { get; set; }

    [Precision(12, 2)]
    public decimal? CustoUnitario { get; set; }

    [Precision(12, 2)]
    public decimal AdicionalUnitario { get; set; }
    // Nulo = sem informação. Nunca presumir aviso ou recusa.
    public bool? AvisoRegistrado { get; set; }
    public bool? RecusouCompra { get; set; }
}
