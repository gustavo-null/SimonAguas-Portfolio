
namespace SimonAguas.API.DTOs.Assistente;

public sealed class ItemPedidoDto
{
    public string? Produto { get; set; }

    public int? Quantidade { get; set; }

    public string? TipoVenda { get; set; }

    public decimal? PrecoReferenciado { get; set; }

    public string? Observacoes { get; set; }
}
