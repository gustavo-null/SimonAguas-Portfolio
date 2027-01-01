namespace SimonAguas.API.DTOs.Vendas;

public class VendaDto
{
    public int Id { get; set; }
    public string? RegistradoPor { get; set; }
    public string? PagamentoRegistradoPor { get; set; }
    public Guid IdSincronizacao { get; set; }
    public int ClienteId { get; set; }
    public string NomeCliente { get; set; } = string.Empty;
    public DateTime DataVenda { get; set; }
    public bool Entrega { get; set; }
    // Vendas anteriores não têm uma confirmação de entrega conhecida.
    public bool EntregaAcompanhada { get; set; }
    public DateTime? DataEntrega { get; set; }
    public string? EntreguePor { get; set; }
    public int VaziosDevolvidos { get; set; }
    public decimal ValorTotal { get; set; }
    public decimal ValorRecebido { get; set; }
    public decimal SaldoPendente { get; set; }
    public string? FormaPagamento { get; set; }
    public DateTime? DataPagamento { get; set; }
    public string? TipoPendencia { get; set; }
    public DateTime? DataVencimento { get; set; }
    public string Situacao { get; set; } = string.Empty;
    public List<ItemVendaDto> Itens { get; set; } = new();

    // Retorno imediato dos garrafões da empresa, separado dos vazios de troca.
    public int RetornosTransferencia => Itens.Where(i => i.Modalidade == "Transferencia").Sum(i => i.Quantidade);
    public decimal TotalAdicionalTransferencia => Itens.Sum(i => i.TotalAdicional);
}
