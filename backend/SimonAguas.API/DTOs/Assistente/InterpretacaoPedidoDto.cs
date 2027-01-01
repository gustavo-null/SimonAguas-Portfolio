namespace SimonAguas.API.DTOs.Assistente;

public sealed class InterpretacaoPedidoDto
{
    public string? Intencao { get; set; }

    // Identificação do cliente
    public string? Cliente { get; set; }
    public string? Telefone { get; set; }
    public string? Endereco { get; set; }

    // Entrega ou retirada
    public string? ModalidadeRecebimento { get; set; }
    public bool UsarEnderecoCadastrado { get; set; }
    public string? PrevisaoEntrega { get; set; }

    // Produtos solicitados
    public List<ItemPedidoDto> Itens { get; set; } = new();

    // Informações de pagamento
    public string? FormaPagamento { get; set; }
    public string? SituacaoPagamento { get; set; }
    public string? PrevisaoPagamento { get; set; }

    // Dados apenas declarados na mensagem; nunca confirmam recebimento.
    public decimal? ValorPagamentoInformado { get; set; }
    public bool PagamentoParcialInformado { get; set; }
    public string? MarcaDevolucao { get; set; }
    public int? QuantidadeDevolucao { get; set; }
    public string? SituacaoDevolucao { get; set; }

    // Histórico do cliente
    public bool ConsultarHistorico { get; set; }
    public string? ReferenciaPedidoAnterior { get; set; }

    // Ambiguidades e alternativas
    public bool PossuiAmbiguidade { get; set; }

    public List<AlternativaPedidoDto> Alternativas
    {
        get;
        set;
    } = new();

    public List<string> PerguntasEsclarecimento
    {
        get;
        set;
    } = new();

    // Informações complementares
    public string? Observacoes { get; set; }

    public List<string> InformacoesFaltantes
    {
        get;
        set;
    } = new();
}
