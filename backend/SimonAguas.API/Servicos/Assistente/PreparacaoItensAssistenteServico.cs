using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;

namespace SimonAguas.API.Servicos.Assistente;

// Interpretação + catálogo + histórico local. Não executa venda, não altera
// estoque, não altera cadastros e não envia informações do banco ao Gemini.
public sealed class PreparacaoItensAssistenteServico(
    SimonAguasContexto banco, VendaServico vendas, TimeProvider? relogio = null)
{
    private const int MaximoVendasHistorico = 10;
    private const int DiasHistorico = 180;
    private const int MaximoItens = 50;
    private const int MaximoOpcoesProduto = 5;

    // clienteConfirmado deve vir da confirmação interna do backend.
    // Não aceitar este objeto diretamente de uma requisição HTTP.
    public async Task<PreviaItensAssistenteDto> PrepararAsync(
        InterpretacaoPedidoDto pedido, ClienteConfirmadoDto? clienteConfirmado,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<int, int>? produtosEscolhidos = null)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        cancellationToken.ThrowIfCancellationRequested();

        var previa = new List<ItemPreviaAssistenteDto>();
        var pendencias = new List<string>();
        var historico = new List<Compra>();

        PreviaItensAssistenteDto Resultado(decimal? total = null) =>
            new(previa, total, historico.Count, pendencias);

        if (pedido.Intencao != "registrar_venda" || pedido.PossuiAmbiguidade ||
            (pedido.Alternativas?.Count ?? 0) > 0)
        {
            pendencias.Add("Esclareça o pedido e confirme que se trata de uma nova venda.");
            return Resultado();
        }

        if (pedido.Itens is null || pedido.Itens.Count == 0 ||
            pedido.Itens.Count > MaximoItens)
        {
            pendencias.Add("Informe os produtos e as quantidades do pedido.");
            return Resultado();
        }

        var produtos = await banco.Produtos.AsNoTracking().Where(p => p.Ativo)
            .ToListAsync(cancellationToken);

        if (clienteConfirmado is not null &&
            await banco.Clientes.AsNoTracking().AnyAsync(
                c => c.Id == clienteConfirmado.Id && c.Ativo, cancellationToken))
            historico = await ConsultarHistoricoAsync(clienteConfirmado.Id, cancellationToken);
        else if (clienteConfirmado is not null)
            pendencias.Add("O cadastro confirmado não está mais ativo. Faça uma nova busca.");

        var itensCalculaveis = new List<(int Indice, CriarItemVendaDto Dto, decimal? Referencia)>();

        for (var i = 0; i < pedido.Itens.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = pedido.Itens[i];
            if (item is null)
            {
                previa.Add(new(i + 1, null, null, null, null, null, null, null, null, null));
                pendencias.Add($"Item {i + 1}: informe os dados do produto.");
                continue;
            }

            Produto? produto = null;
            string? origemProduto = null;
            string? origemModalidade = null;
            var nomeBusca = NormalizarProduto(item.Produto);

            if (!string.IsNullOrEmpty(nomeBusca))
            {
                var encontrados = produtos.Where(p => NormalizarProduto(p.Nome) == nomeBusca).ToList();
                if (encontrados.Count == 1)
                {
                    produto = encontrados[0];
                    origemProduto = "mensagem";
                }
            }
            // Alternativas são calculadas novamente no backend. A escolha
            // explícita do operador só resolve um produto não identificado;
            // nunca substitui uma marca explícita já identificada na mensagem.
            var opcoes = produto is null
                ? MontarOpcoes(produtos, historico)
                : new List<OpcaoProdutoAssistenteDto>();
            var recebeuEscolha = produtosEscolhidos is not null &&
                produtosEscolhidos.TryGetValue(i + 1, out _);

            if (recebeuEscolha && produto is null)
            {
                var idEscolhido = produtosEscolhidos![i + 1];
                if (opcoes.Any(o => o.ProdutoId == idEscolhido))
                {
                    produto = produtos.Single(p => p.Id == idEscolhido);
                    origemProduto = "funcionario";
                }
                else
                    pendencias.Add($"Item {i + 1}: opção de produto inválida ou indisponível. Revise as opções.");
            }
            else if (produto is null && string.IsNullOrEmpty(nomeBusca))
            {
                // Um produto genérico pode ser sugerido pelo hábito, mas uma
                // marca explícita desconhecida nunca é trocada automaticamente.
                var habitualId = ProdutoHabitual(historico);
                produto = produtos.SingleOrDefault(p => p.Id == habitualId);
                if (produto is not null)
                {
                    origemProduto = "historico";
                    pendencias.Add($"Item {i + 1}: confirme a marca sugerida pelo histórico ({produto.Nome}).");
                }
            }

            if (produto is null)
                pendencias.Add($"Item {i + 1}: confirme qual produto ativo o cliente quer.");

            var modalidade = InterpretarModalidade(item.TipoVenda);
            if (modalidade.HasValue)
                origemModalidade = "mensagem";
            else if (string.IsNullOrWhiteSpace(item.TipoVenda) && produto is not null)
            {
                modalidade = ModalidadeHabitual(historico, produto.Id);
                if (modalidade.HasValue)
                {
                    origemModalidade = "historico";
                    pendencias.Add($"Item {i + 1}: confirme a modalidade sugerida pelo histórico.");
                }
            }
            if (!modalidade.HasValue)
                pendencias.Add($"Item {i + 1}: confirme se é troca, garrafão completo ou transferência.");

            if (item.Quantidade is null or <= 0)
                pendencias.Add($"Item {i + 1}: informe uma quantidade válida.");

            previa.Add(new(i + 1, item.Produto, produto?.Id, produto?.Nome,
                item.Quantidade, modalidade?.ToString(), origemProduto, origemModalidade, null, null)
            {
                OpcoesProduto = produto is null ? opcoes : Array.Empty<OpcaoProdutoAssistenteDto>()
            });

            if (produto is null || !modalidade.HasValue || item.Quantidade is null or <= 0)
                continue;

            // Um valor extraído de mensagem ou histórico nunca é usado como preço
            // negociado. O funcionário deverá informar esse valor em etapa própria.
            if (modalidade == ModalidadeVenda.GarrafaoCompleto && produto.PrecoCompleto is null)
            {
                pendencias.Add($"Item {i + 1}: garrafão completo com preço negociado. Informe o preço acordado.");
                continue;
            }

            if (modalidade == ModalidadeVenda.Transferencia)
                pendencias.Add($"Item {i + 1}: confirme as condições específicas da transferência, inclusive aviso e recusa quando aplicáveis.");

            itensCalculaveis.Add((i, new CriarItemVendaDto
            {
                ProdutoId = produto.Id,
                Quantidade = item.Quantidade.Value,
                Modalidade = modalidade.Value
            }, item.PrecoReferenciado));
        }

        if (itensCalculaveis.Count == 0)
            return Resultado();

        cancellationToken.ThrowIfCancellationRequested();
        // Método oficial do sistema. Prepara entidades temporárias e não as grava.
        var calculo = await vendas.PrepararItensAsync(itensCalculaveis.Select(i => i.Dto).ToList());
        cancellationToken.ThrowIfCancellationRequested();
        if (calculo.Erro is not null || calculo.Itens.Count != itensCalculaveis.Count)
        {
            pendencias.Add(calculo.Erro ?? "Não foi possível calcular os itens.");
            return Resultado();
        }

        var precoDivergente = false;
        for (var i = 0; i < itensCalculaveis.Count; i++)
        {
            var entrada = itensCalculaveis[i];
            var calculado = calculo.Itens[i];
            previa[entrada.Indice] = previa[entrada.Indice] with
            {
                PrecoUnitario = calculado.PrecoUnitario,
                Subtotal = calculado.PrecoUnitario * calculado.Quantidade
            };

            if (entrada.Referencia.HasValue && entrada.Referencia != calculado.PrecoUnitario)
            {
                precoDivergente = true;
                pendencias.Add($"Item {entrada.Indice + 1}: o preço citado não corresponde ao preço atual. Confira com o cliente.");
            }
        }

        // Não apresentar uma soma parcial como total de todo o pedido.
        return Resultado(!precoDivergente && itensCalculaveis.Count == pedido.Itens.Count
            ? calculo.ValorTotal : null);
    }

    private async Task<List<Compra>> ConsultarHistoricoAsync(int clienteId, CancellationToken token)
    {
        var agora = (relogio ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        var inicio = agora.AddDays(-DiasHistorico);

        // Exclui entregas conhecidamente pendentes. Vendas antigas sem
        // acompanhamento são consideradas registros de compra, não entregas confirmadas.
        var ids = await banco.Vendas.AsNoTracking()
            .Where(v => v.ClienteId == clienteId && v.DataVenda >= inicio && v.DataVenda <= agora &&
                (!v.Entrega || !v.EntregaAcompanhada || v.DataEntrega != null))
            .OrderByDescending(v => v.DataVenda).ThenByDescending(v => v.Id)
            .Take(MaximoVendasHistorico).Select(v => v.Id).ToListAsync(token);

        if (ids.Count == 0)
            return [];

        var itens = await banco.ItensVenda.AsNoTracking()
            .Where(i => ids.Contains(i.VendaId) && i.Quantidade > 0)
            .Select(i => new { i.VendaId, i.ProdutoId, i.Modalidade }).ToListAsync(token);

        // PEPS pode dividir uma venda em várias linhas; contamos cada venda uma
        // única vez, e não a quantidade de linhas ou garrafões.
        return itens.GroupBy(i => i.VendaId).Select(g => new Compra(
            g.Select(i => (i.ProdutoId, i.Modalidade)).Distinct().ToList())).ToList();
    }

    private static List<OpcaoProdutoAssistenteDto> MontarOpcoes(
        List<Produto> produtos, List<Compra> compras) =>
        produtos.Select(p => new OpcaoProdutoAssistenteDto(
                p.Id, p.Nome,
                compras.Count(c => c.Itens.Any(i => i.ProdutoId == p.Id)),
                ModalidadeHabitual(compras, p.Id)?.ToString()))
            .OrderByDescending(o => o.ComprasComProduto)
            .ThenBy(o => o.Nome, StringComparer.OrdinalIgnoreCase)
            .ThenBy(o => o.ProdutoId)
            .Take(MaximoOpcoesProduto).ToList();

    private static int? ProdutoHabitual(List<Compra> compras)
    {
        var votos = compras.Select(c => c.Itens.Select(i => i.ProdutoId).Distinct().ToArray())
            .Where(ids => ids.Length == 1).Select(ids => ids[0]);
        var lider = votos.GroupBy(id => id).OrderByDescending(g => g.Count()).FirstOrDefault();
        return lider is not null && FrequenciaSuficiente(lider.Count(), compras.Count)
            ? lider.Key : null;
    }

    private static ModalidadeVenda? ModalidadeHabitual(List<Compra> compras, int produtoId)
    {
        var elegiveis = compras.Where(c => c.Itens.Any(i => i.ProdutoId == produtoId)).ToList();
        var votos = elegiveis.Select(c => c.Itens.Where(i => i.ProdutoId == produtoId)
                .Select(i => i.Modalidade).Distinct().ToArray())
            .Where(m => m.Length == 1).Select(m => m[0]);
        var lider = votos.GroupBy(m => m).OrderByDescending(g => g.Count()).FirstOrDefault();
        // Transferência envolve regras especiais e não deve ser presumida.
        return lider is not null &&
            (lider.Key is ModalidadeVenda.Troca or ModalidadeVenda.GarrafaoCompleto) &&
            FrequenciaSuficiente(lider.Count(), elegiveis.Count)
                ? lider.Key : null;
    }

    // Pelo menos duas compras independentes e 70% dos registros analisados.
    private static bool FrequenciaSuficiente(int votos, int total) =>
        votos >= 2 && total > 0 && votos * 100 >= total * 70;

    private static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return string.Empty;
        var sb = new StringBuilder();
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }
        return sb.ToString();
    }

    private static string NormalizarProduto(string? texto)
    {
        var termos = Normalizar(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Concat(termos.Where(t =>
            t is not ("agua" or "aguas" or "mineral" or "garrafao" or "garrafoes")));
    }

    private static ModalidadeVenda? InterpretarModalidade(string? texto) =>
        string.Concat(Normalizar(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries)) switch
        {
            "troca" or "trocadeagua" => ModalidadeVenda.Troca,
            "completo" or "garrafaocompleto" => ModalidadeVenda.GarrafaoCompleto,
            "transferencia" or "transferenciadeagua" => ModalidadeVenda.Transferencia,
            _ => null
        };

    private sealed record Compra(List<(int ProdutoId, ModalidadeVenda Modalidade)> Itens);
}
