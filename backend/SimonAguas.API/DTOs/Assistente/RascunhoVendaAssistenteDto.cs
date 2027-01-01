using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.DTOs.Assistente;

// Estado temporário da revisão interna. Não é um contrato de API pública.
public sealed class RascunhoVendaAssistenteDto
{
    public bool IntencaoValida { get; init; }
    public ClienteConfirmadoDto? Cliente { get; init; }
    public bool? Entrega { get; set; }
    public bool RecebimentoConfirmado { get; set; }
    public string? Endereco { get; set; }
    public List<ItemRascunhoAssistenteDto> Itens { get; } = new();
    public PagamentoRascunho? Pagamento { get; set; }
    public decimal? ValorRecebidoConfirmado { get; set; }
    public DateOnly? Vencimento { get; set; }
    public int? VaziosDevolvidos { get; set; }
    public List<VaziosProdutoDto>? VaziosPorProduto { get; set; }
}

public enum PagamentoRascunho
{
    DinheiroRecebido = 1,
    PixRecebido = 2,
    Fiado = 3,
    PixPendente = 4
}

public sealed record ItemRascunhoAssistenteDto(
    int? ProdutoId, int? Quantidade, ModalidadeVenda? Modalidade,
    decimal? PrecoNegociado = null, decimal? PrecoConfirmado = null);

public sealed record ItemRevisaoAssistenteDto(
    int Posicao, string? Produto, int? Quantidade, ModalidadeVenda? Modalidade,
    decimal? PrecoUnitario, decimal? Subtotal);

public sealed record ProdutoRascunhoAssistenteDto(
    int Id, string Nome, decimal PrecoTroca, decimal? PrecoCompleto);

public sealed record RevisaoVendaAssistenteDto(
    IReadOnlyList<ItemRevisaoAssistenteDto> Itens, decimal? Total,
    IReadOnlyDictionary<int, int> EmprestimosEstimados,
    IReadOnlyList<string> Pendencias)
{
    public bool RevisaoCompleta => Pendencias.Count == 0;
    // Não há execução de venda nesta etapa, nem mesmo com a revisão completa.
    public bool PodeRegistrar => false;
}
