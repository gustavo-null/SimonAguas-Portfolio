using System.ComponentModel.DataAnnotations;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.DTOs.Vendas;

public class CriarVendaDto
{
    public Guid? IdSincronizacao { get; set; }

    [Range(1, int.MaxValue)]
    public int ClienteId { get; set; }

    public DateTimeOffset? DataVenda { get; set; }

    public bool Entrega { get; set; }

    [Range(0, int.MaxValue)]
    [System.Text.Json.Serialization.JsonRequired]
    public int VaziosDevolvidos { get; set; }

    // Em trocas mistas parciais, indicar as marcas recebidas. Omitidas = zero.
    public List<VaziosProdutoDto>? VaziosPorProduto { get; set; }

    [Required]
    [MinLength(1)]
    public List<CriarItemVendaDto> Itens { get; set; } = new();

    [EnumDataType(typeof(FormaPagamento))]
    public FormaPagamento? FormaPagamento { get; set; }

    [EnumDataType(typeof(TipoPendencia))]
    public TipoPendencia? TipoPendencia { get; set; }

    public DateOnly? DataVencimento { get; set; }
}

public sealed class VaziosProdutoDto
{
    [Range(1, int.MaxValue)]
    public int ProdutoId { get; set; }

    [Range(0, int.MaxValue)]
    public int Quantidade { get; set; }
}
