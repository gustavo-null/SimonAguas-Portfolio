namespace SimonAguas.API.DTOs.Relatorios;

public class ResumoFinanceiroDto
{
    public DateOnly DataInicio { get; set; }
    public DateOnly DataFim { get; set; }

    // Vendas
    public int QuantidadeVendas { get; set; }
    public int GarrafoesVendidos { get; set; }
    public decimal TotalVendido { get; set; }

    // Recebimentos
    public decimal TotalDinheiro { get; set; }
    public decimal TotalPix { get; set; }
    public decimal TotalRecebido { get; set; }

    // Pendências
    public decimal TotalFiadoPendente { get; set; }
    public decimal TotalPixPendente { get; set; }
    public decimal TotalPendente { get; set; }

    // Despesas
    public decimal TotalCompraAgua { get; set; }
    public decimal TotalOutrasDespesas { get; set; }
    public decimal TotalDespesas { get; set; }

    // Resultado financeiro
    public decimal SaldoCaixa { get; set; }
    public List<int> VendasComCustoIncompleto { get; set; } = new();
    public decimal CustoConhecido { get; set; }
    public decimal? CustoProdutosVendidos { get; set; }
    public decimal? LucroBruto { get; set; }
    public decimal? LucroEstimado { get; set; }

    // Já incluído em TotalVendido.
    public decimal TotalAdicionalTransferencia { get; set; }
    public int GarrafoesTransferidos { get; set; }
}
