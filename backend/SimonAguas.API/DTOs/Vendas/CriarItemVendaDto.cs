using System.ComponentModel.DataAnnotations;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.DTOs.Vendas;

public class CriarItemVendaDto
{
    [Range(1, int.MaxValue)]
    public int ProdutoId { get; set; }

    [EnumDataType(typeof(ModalidadeVenda))]
    public ModalidadeVenda Modalidade { get; set; }

    [Range(1, int.MaxValue)]
    public int Quantidade { get; set; }

    [Range(typeof(decimal), "0.01", "9999999999.99",
        ParseLimitsInInvariantCulture = true)]
    public decimal? PrecoNegociado { get; set; }

    // Valor unitário visto no celular. A API confere o preço antes de gravar.
    [Range(typeof(decimal), "0.01", "9999999999.99",
        ParseLimitsInInvariantCulture = true)]
    public decimal? PrecoUnitarioEsperado { get; set; }

    // Nulo = sem informação. Nunca presumir aviso ou recusa.
    public bool? AvisoRegistrado { get; set; }
    public bool? RecusouCompra { get; set; }
}
