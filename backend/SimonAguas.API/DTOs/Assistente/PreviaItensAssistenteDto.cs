namespace SimonAguas.API.DTOs.Assistente;

public sealed record PreviaItensAssistenteDto(
    IReadOnlyList<ItemPreviaAssistenteDto> Itens,
    decimal? ValorTotalEstimado,
    int VendasHistoricoAnalisadas,
    IReadOnlyList<string> Pendencias)
{
    // Mesmo uma estimativa completa não autoriza a execução da venda.
    public bool RequerConfirmacao => true;
}

public sealed record ItemPreviaAssistenteDto(
    int Posicao,
    string? ProdutoSolicitado,
    int? ProdutoId,
    string? Produto,
    int? Quantidade,
    string? Modalidade,
    string? OrigemProduto,
    string? OrigemModalidade,
    decimal? PrecoUnitario,
    decimal? Subtotal)
{
    public IReadOnlyList<OpcaoProdutoAssistenteDto> OpcoesProduto { get; init; } =
        Array.Empty<OpcaoProdutoAssistenteDto>();
}

public sealed record OpcaoProdutoAssistenteDto(
    int ProdutoId,
    string Nome,
    int ComprasComProduto,
    string? ModalidadeHabitual);
