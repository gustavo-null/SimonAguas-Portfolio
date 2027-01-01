namespace SimonAguas.API.DTOs.ContasReceber;

public class ContaReceberDto
{
    public int Id { get; set; }
    public Guid IdSincronizacao { get; set; }
    public int VendaId { get; set; }
    public int ClienteId { get; set; }
    public string NomeCliente { get; set; } = string.Empty;
    public string? Telefone { get; set; }
    public DateTime DataVenda { get; set; }
    public DateTime? DataVencimento { get; set; }
    public string TipoPendencia { get; set; } = string.Empty;
    public decimal ValorTotal { get; set; }
    public decimal ValorRecebido { get; set; }
    public decimal SaldoPendente { get; set; }
    public bool Vencida { get; set; }
}