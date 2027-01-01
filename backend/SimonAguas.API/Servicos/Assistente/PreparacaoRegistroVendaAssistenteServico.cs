using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

// Sem escrita: prepara somente os campos expressamente revisados pelo funcionário.
public sealed class PreparacaoRegistroVendaAssistenteServico(MontagemRascunhoVendaServico montagem)
{
    public async Task<(CriarVendaDto? Dto, string? Erro)> PrepararAsync(
        RascunhoVendaAssistenteDto r, Guid id, CancellationToken token = default)
    {
        if (id == Guid.Empty)
            return (null, "Identificador inválido.");

        var revisao = await montagem.RevisarAsync(r, token);
        if (!revisao.RevisaoCompleta || !revisao.Total.HasValue)
            return (null, string.Join(" ", revisao.Pendencias));

        var dto = new CriarVendaDto
        {
            IdSincronizacao = id,
            ClienteId = r.Cliente!.Id,
            Entrega = r.Entrega!.Value,
            VaziosDevolvidos = r.VaziosDevolvidos!.Value,
            VaziosPorProduto = r.VaziosPorProduto?.Select(v => new VaziosProdutoDto
            {
                ProdutoId = v.ProdutoId, Quantidade = v.Quantidade
            }).ToList(),
            Itens = r.Itens.Select(i => new CriarItemVendaDto
            {
                ProdutoId = i.ProdutoId!.Value,
                Quantidade = i.Quantidade!.Value,
                Modalidade = i.Modalidade!.Value,
                PrecoNegociado = i.PrecoNegociado,
                PrecoUnitarioEsperado = i.PrecoConfirmado
            }).ToList()
        };

        switch (r.Pagamento)
        {
            case PagamentoRascunho.DinheiroRecebido:
                dto.FormaPagamento = FormaPagamento.Dinheiro;
                break;
            case PagamentoRascunho.PixRecebido:
                dto.FormaPagamento = FormaPagamento.Pix;
                break;
            case PagamentoRascunho.Fiado:
                dto.TipoPendencia = TipoPendencia.Fiado;
                dto.DataVencimento = r.Vencimento;
                break;
            case PagamentoRascunho.PixPendente:
                dto.TipoPendencia = TipoPendencia.PixPendente;
                dto.DataVencimento = r.Vencimento;
                break;
            default:
                return (null, "Confirme o pagamento.");
        }
        return (dto, null);
    }
}
