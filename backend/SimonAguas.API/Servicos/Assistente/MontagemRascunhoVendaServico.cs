using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

public sealed class MontagemRascunhoVendaServico(
    SimonAguasContexto banco, VendaServico vendas)
{
    public static RascunhoVendaAssistenteDto Criar(
        InterpretacaoPedidoDto pedido, ClienteConfirmadoDto? cliente,
        PreviaItensAssistenteDto previa)
    {
        var rascunho = new RascunhoVendaAssistenteDto
        {
            IntencaoValida = pedido.Intencao == "registrar_venda" &&
                !pedido.PossuiAmbiguidade && (pedido.Alternativas?.Count ?? 0) == 0,
            Cliente = cliente,
            Entrega = cliente?.EntregaConfirmada ?? (pedido.ModalidadeRecebimento switch
            {
                "entrega" => (bool?)true,
                "retirada" => false,
                _ => null
            }),
            RecebimentoConfirmado = cliente?.EntregaConfirmada.HasValue == true,
            Endereco = cliente?.EntregaConfirmada == true ? cliente.Endereco : null
        };
        foreach (var item in previa.Itens)
        {
            ModalidadeVenda? modalidade = Enum.TryParse<ModalidadeVenda>(item.Modalidade,
                out var valor) && Enum.IsDefined(valor) ? valor : null;
            rascunho.Itens.Add(new(item.ProdutoId, item.Quantidade, modalidade));
        }
        // Não importar pagamento, vazios ou preço negociado como confirmados.
        // Endereço só é confirmado pelo cadastro novo explicitamente revisado.
        return rascunho;
    }

    // Iguala somente capitalização e espaços. Não altera números, acentos,
    // complementos ou pontuação do endereço cadastrado.
    public static bool EnderecosEquivalentes(string? primeiro, string? segundo)
    {
        if (string.IsNullOrWhiteSpace(primeiro) || string.IsNullOrWhiteSpace(segundo))
            return false;
        static string Normalizar(string valor) => string.Join(" ",
            valor.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return string.Equals(Normalizar(primeiro), Normalizar(segundo),
            StringComparison.OrdinalIgnoreCase);
    }

    public async Task<List<ProdutoRascunhoAssistenteDto>> CatalogoAsync(
        CancellationToken token = default) =>
        await banco.Produtos.AsNoTracking().Where(p => p.Ativo)
            .OrderBy(p => p.Nome).ThenBy(p => p.Id)
            .Select(p => new ProdutoRascunhoAssistenteDto(
                p.Id, p.Nome, p.PrecoTroca, p.PrecoCompleto))
            .ToListAsync(token);

    public async Task<RevisaoVendaAssistenteDto> RevisarAsync(
        RascunhoVendaAssistenteDto r, CancellationToken token = default)
    {
        var pendencias = new List<string>();
        var itens = new List<ItemRevisaoAssistenteDto>();
        var emprestimos = new Dictionary<int, int>();
        decimal? total = null;
        if (!r.IntencaoValida)
            pendencias.Add("Esclareça a intenção e as alternativas do pedido.");
        var cliente = r.Cliente is null ? null : await banco.Clientes.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == r.Cliente.Id && c.Ativo, token);

        if (cliente is null || cliente.Nome != r.Cliente?.Nome)
            pendencias.Add("Identifique e confirme um cliente ativo.");
        if (!r.RecebimentoConfirmado || !r.Entrega.HasValue)
            pendencias.Add("Confirme entrega ou retirada.");
        if (r.Entrega == true)
        {
            if (string.IsNullOrWhiteSpace(r.Endereco))
                pendencias.Add("Confirme o endereço de entrega.");
            else if (cliente is not null &&
                !EnderecosEquivalentes(r.Endereco, cliente.Endereco))
                pendencias.Add("Endereço diferente do cadastro. A venda atual não guarda um endereço específico; não prossiga sem resolver isso.");
        }

        var dtos = new List<CriarItemVendaDto>();
        var catalogo = await CatalogoAsync(token);
        var produtos = catalogo.ToDictionary(p => p.Id);
        if (r.Itens.Count is < 1 or > 50)
            pendencias.Add("Informe de 1 a 50 itens.");
        else
        {
            for (int i = 0; i < r.Itens.Count; i++)
            {
                var item = r.Itens[i];
                var produto = item.ProdutoId.HasValue
                    ? produtos.GetValueOrDefault(item.ProdutoId.Value) : null;
                itens.Add(new(i + 1, produto?.Nome, item.Quantidade, item.Modalidade, null, null));
                if (produto is null || item.Quantidade is null or <= 0 ||
                    !item.Modalidade.HasValue || !Enum.IsDefined(item.Modalidade.Value))
                {
                    pendencias.Add($"Item {i+1}: informe produto ativo, quantidade e modalidade.");
                    continue;
                }
                if (item.Modalidade == ModalidadeVenda.Transferencia)
                    pendencias.Add($"Item {i+1}: transferência precisa da revisão específica de aviso e recusa (fora desta etapa).");
                dtos.Add(new()
                {
                    ProdutoId = produto.Id,
                    Quantidade = item.Quantidade.Value,
                    Modalidade = item.Modalidade.Value,
                    PrecoNegociado = item.PrecoNegociado
                });
            }
            if (dtos.Count == r.Itens.Count)
            {
                token.ThrowIfCancellationRequested();
                var calculo = await vendas.PrepararItensAsync(dtos);
                if (calculo.Erro is not null || calculo.Itens.Count != dtos.Count)
                    pendencias.Add(calculo.Erro ?? "Não foi possível calcular os itens.");
                else
                {
                    total = calculo.ValorTotal;
                    for (int i = 0; i < calculo.Itens.Count; i++)
                    {
                        var item = calculo.Itens[i];
                        itens[i] = itens[i] with
                        {
                            PrecoUnitario = item.PrecoUnitario,
                            Subtotal = item.PrecoUnitario * item.Quantidade
                        };
                        if (r.Itens[i].PrecoConfirmado != item.PrecoUnitario)
                            pendencias.Add($"Item {i+1}: confirme produto, modalidade, quantidade e preço atual.");
                    }
                }
                if (!r.VaziosDevolvidos.HasValue)
                    pendencias.Add("Informe quantos vazios voltaram (inclusive zero).");
                else
                {
                    // Mesmo cálculo usado na venda real, apenas em memória.
                    var resultado = EmprestimosDaVenda.Calcular(new CriarVendaDto
                    {
                        Itens = dtos,
                        VaziosDevolvidos = r.VaziosDevolvidos.Value,
                        VaziosPorProduto = r.VaziosPorProduto
                    });
                    if (resultado.Erro is not null)
                        pendencias.Add(resultado.Erro);
                    else
                        emprestimos = resultado.Pendentes;
                }
            }
        }
        if (!r.Pagamento.HasValue || !Enum.IsDefined(r.Pagamento.Value))
            pendencias.Add("Confirme a situação do pagamento.");
        else if (r.Pagamento is PagamentoRascunho.DinheiroRecebido or PagamentoRascunho.PixRecebido)
        {
            if (!total.HasValue || r.ValorRecebidoConfirmado != total)
                pendencias.Add("Confira novamente o valor integral realmente recebido.");
        }
        else if (r.Pagamento == PagamentoRascunho.Fiado)
        {
            if (!r.Vencimento.HasValue)
                pendencias.Add("Informe a data combinada para o fiado.");
            if (cliente is not null && await banco.Vendas.AsNoTracking().AnyAsync(v =>
                v.ClienteId == cliente.Id && v.ContaReceber != null &&
                v.ContaReceber.TipoPendencia == TipoPendencia.Fiado &&
                v.ValorTotal > (v.Pagamentos.Sum(p => (decimal?)p.Valor) ?? 0m), token))
                pendencias.Add("O cliente possui fiado em aberto.");
        }
        token.ThrowIfCancellationRequested();
        return new(itens, total, emprestimos, pendencias);
    }
}
