
namespace SimonAguas.API.DTOs.Assistente;

public sealed class AlternativaPedidoDto
{
    public string? Descricao { get; set; }

    public List<ItemPedidoDto> Itens { get; set; } = new();

    public string? FormaPagamento { get; set; }

    public string? ModalidadeRecebimento { get; set; }

    public string? Endereco { get; set; }

    public string? Observacoes { get; set; }
}
