using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

// A escrita é permitida exclusivamente no modo local autenticado e confirmado.
public static class RascunhoVendaConsole
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");

    public static async Task<bool> ExecutarAsync(IServiceProvider servicos,
        InterpretacaoPedidoDto pedido, ClienteConfirmadoDto? cliente,
        PreviaItensAssistenteDto previa, bool permitirRegistrar = false)
    {
        var r = MontagemRascunhoVendaServico.Criar(pedido, cliente, previa);
        if (!r.IntencaoValida)
        {
            Console.WriteLine("Esclareça o pedido antes de montar o rascunho.");
            return true;
        }
        Console.WriteLine();
        Console.WriteLine(permitirRegistrar ? "=== RASCUNHO EDITÁVEL (REGISTRO LOCAL) ===" : "=== RASCUNHO EDITÁVEL (SOMENTE PRÉVIA) ===");
        while (true)
        {
            // Escopo novo por revisão: releitura de preços e cliente.
            await using var escopo = servicos.CreateAsyncScope();
            var montagem = escopo.ServiceProvider.GetRequiredService<MontagemRascunhoVendaServico>();
            var revisao = await montagem.RevisarAsync(r);
            Mostrar(r, pedido, revisao);
            Console.WriteLine("1 - Confirmar entrega/retirada e endereço");
            Console.WriteLine("2 - Editar, adicionar ou remover item");
            Console.WriteLine("3 - Informar pagamento");
            Console.WriteLine("4 - Informar garrafões vazios");
            Console.WriteLine("5 - Confirmar itens e preços exibidos");
            Console.WriteLine(permitirRegistrar ? "6 - Revisar e registrar venda" : "6 - Finalizar apenas a revisão");
            Console.WriteLine("0 - Descartar rascunho / voltar");
            Console.Write("Escolha: ");
            switch (Console.ReadLine()?.Trim())
            {
                case "1":
                    EditarEntrega(r, pedido);
                    break;
                case "2":
                    await EditarItensAsync(r, montagem);
                    break;
                case "3":
                    EditarPagamento(r, revisao);
                    break;
                case "4":
                    EditarVazios(r, revisao);
                    break;
                case "5":
                    if (revisao.Total is null || revisao.Itens.Count != r.Itens.Count)
                    {
                        Console.WriteLine("Resolva os produtos, modalidades, quantidades e preços primeiro.");
                        break;
                    }
                    Console.Write("Confirma todos os itens, quantidades, modalidades e preços acima? (s/N): ");
                    if (Console.ReadLine()?.Trim().Equals("s", StringComparison.OrdinalIgnoreCase) == true)
                        for (int i = 0; i < r.Itens.Count; i++)
                            r.Itens[i] = r.Itens[i] with { PrecoConfirmado = revisao.Itens[i].PrecoUnitario };
                    break;
                case "6":
                    if (!revisao.RevisaoCompleta)
                    {
                        Console.WriteLine("Ainda existem pendências. Resolva-as antes de finalizar a revisão.");
                        break;
                    }
                    if (!permitirRegistrar)
                    {
                        Console.WriteLine("REVISÃO COMPLETA — ainda não registrada.");
                        return true;
                    }
                    Console.WriteLine($"Confirmar venda de {Dinheiro(revisao.Total)} para {Seguro(r.Cliente?.Nome)}?");
                    Console.WriteLine("Isso registra a venda e aplica as regras de estoque, pagamento e garrafões.");
                    Console.Write("Digite REGISTRAR para gravar, ou Enter para voltar: ");
                    if (Console.ReadLine()?.Trim() != "REGISTRAR")
                        break;
                    var chave = Guid.NewGuid();
                    Console.WriteLine($"Identificador da operação: {chave}");
                    try
                    {
                        // Não reutilizar o contexto que rastreou preços durante a prévia.
                        await using var escopoPreparacao = servicos.CreateAsyncScope();
                        var preparacao = escopoPreparacao.ServiceProvider
                            .GetRequiredService<PreparacaoRegistroVendaAssistenteServico>();
                        var pronta = await preparacao.PrepararAsync(r, chave);
                        if (pronta.Dto is null)
                        {
                            Console.WriteLine($"Registro bloqueado: {Seguro(pronta.Erro)}");
                            break;
                        }
                        await using var escopoRegistro = servicos.CreateAsyncScope();
                        var registro = escopoRegistro.ServiceProvider.GetRequiredService<RegistroVendaAssistenteServico>();
                        var resultado = await registro.RegistrarAsync(pronta.Dto, r.Cliente!);
                        if (resultado.Venda is null)
                        {
                            Console.WriteLine($"Registro recusado: {Seguro(resultado.Erro)}");
                            // Sem nova tentativa automática ou nova chave.
                            return true;
                        }
                        Console.WriteLine($"VENDA REGISTRADA — ID {resultado.Venda.Id} | {Dinheiro(resultado.Venda.ValorTotal)}");
                        Console.WriteLine(resultado.JaExistia ? "Operação já existente; não foi duplicada." : "Venda gravada pelo serviço oficial.");
                        return true;
                    }
                    catch (Exception)
                    {
                        Console.WriteLine("Resultado não confirmado. Não repita o pedido antes de verificar o identificador acima no banco local.");
                        return false;
                    }
                case null:
                case "0":
                case "sair":
                    Console.WriteLine("Rascunho descartado.");
                    return true;
                default:
                    Console.WriteLine("Escolha uma opção válida.");
                    break;
            }
        }
    }

    private static void Mostrar(RascunhoVendaAssistenteDto r, InterpretacaoPedidoDto pedido,
        RevisaoVendaAssistenteDto revisao)
    {
        Console.WriteLine();
        Console.WriteLine("--- REVISÃO ATUAL ---");
        Console.WriteLine($"Cliente: {Seguro(r.Cliente?.Nome)}");
        Console.WriteLine($"Recebimento: {(r.Entrega == true ? "entrega" : r.Entrega == false ? "retirada" : "pendente")} {(r.RecebimentoConfirmado ? "(confirmado)" : "(não confirmado)")}");
        if (r.Entrega == true)
            Console.WriteLine($"Endereço: {Seguro(r.Endereco)}");
        foreach (var item in revisao.Itens)
            Console.WriteLine($"Item {item.Posicao}: {item.Quantidade?.ToString() ?? "?"} x {Seguro(item.Produto)} | {item.Modalidade?.ToString() ?? "?"} | unitário {Dinheiro(item.PrecoUnitario)} | subtotal {Dinheiro(item.Subtotal)}");
        Console.WriteLine($"Total estimado: {Dinheiro(revisao.Total)}");
        Console.WriteLine($"Mensagem sobre pagamento: {Seguro(pedido.FormaPagamento)} / {Seguro(pedido.SituacaoPagamento)} / {Seguro(pedido.PrevisaoPagamento)}");
        Console.WriteLine($"Pagamento escolhido: {r.Pagamento?.ToString() ?? "pendente"}");
        if (r.Vencimento.HasValue)
            Console.WriteLine($"Vencimento: {r.Vencimento.Value:dd/MM/yyyy}");
        Console.WriteLine($"Vazios devolvidos: {r.VaziosDevolvidos?.ToString() ?? "pendente"}");
        foreach (var e in revisao.EmprestimosEstimados)
            Console.WriteLine($"Empréstimo previsto: produto ID {e.Key}, {e.Value} garrafão(ões).");
        Console.WriteLine($"Pendências: {revisao.Pendencias.Count}");
        foreach (var p in revisao.Pendencias)
            Console.WriteLine($"- {Seguro(p)}");
        Console.WriteLine("Nenhuma venda ou pagamento registrado.");
    }

    private static void EditarEntrega(RascunhoVendaAssistenteDto r, InterpretacaoPedidoDto pedido)
    {
        Console.Write("1 - Entrega | 2 - Retirada | Enter - manter: ");
        var escolha = Console.ReadLine()?.Trim();
        if (escolha is not ("1" or "2"))
            return;
        r.Entrega = escolha == "1";
        r.RecebimentoConfirmado = true;
        r.Endereco = null;
        if (r.Entrega == false)
            return;
        var cadastrado = r.Cliente?.Endereco;
        Console.WriteLine($"1 - Endereço cadastrado: {Seguro(cadastrado)}");
        Console.WriteLine($"2 - Endereço mencionado: {Seguro(pedido.Endereco)}");
        Console.WriteLine("3 - Digitar endereço para revisão (não altera cadastro)");
        Console.Write("Escolha ou Enter para deixar pendente: ");
        switch (Console.ReadLine()?.Trim())
        {
            case "1":
                r.Endereco = cadastrado;
                break;
            case "2":
                r.Endereco = pedido.Endereco;
                break;
            case "3":
                Console.Write("Endereço: ");
                r.Endereco = Console.ReadLine()?.Trim();
                break;
        }
        if (r.Endereco?.Length > 250)
        {
            r.Endereco = null;
            Console.WriteLine("Endereço muito longo.");
        }
    }

    private static async Task EditarItensAsync(RascunhoVendaAssistenteDto r,
        MontagemRascunhoVendaServico montagem)
    {
        Console.Write("Número do item, A para adicionar, R para remover, Enter para voltar: ");
        var escolha = Console.ReadLine()?.Trim().ToUpperInvariant();
        if (escolha == "R")
        {
            Console.Write("Número do item a remover: ");
            if (int.TryParse(Console.ReadLine(), out int remover) && remover >= 1 && remover <= r.Itens.Count)
            {
                r.Itens.RemoveAt(remover - 1);
                InvalidarVazios(r);
            }
            return;
        }
        int posicao;
        if (escolha == "A")
        {
            if (r.Itens.Count >= 50)
                return;
            posicao = r.Itens.Count;
        }
        else if (int.TryParse(escolha, out var numero) && numero >= 1 && numero <= r.Itens.Count)
            posicao = numero - 1;
        else
            return;

        var catalogo = await montagem.CatalogoAsync();
        foreach (var p in catalogo)
            Console.WriteLine($"ID {p.Id} - {Seguro(p.Nome)} | troca {Dinheiro(p.PrecoTroca)} | completo {Dinheiro(p.PrecoCompleto)}");
        Console.Write("ID do produto (Enter cancela edição): ");
        if (!int.TryParse(Console.ReadLine(), out int id))
            return;
        var produto = catalogo.SingleOrDefault(p => p.Id == id);
        if (produto is null)
            return;
        Console.Write("Quantidade positiva: ");
        if (!int.TryParse(Console.ReadLine(), out int quantidade) || quantidade <= 0)
            return;
        Console.Write("1 - Troca | 2 - Garrafão completo | 3 - Transferência: ");
        if (!int.TryParse(Console.ReadLine(), out int tipo) || !Enum.IsDefined((ModalidadeVenda)tipo))
            return;
        var modalidade = (ModalidadeVenda)tipo;
        decimal? negociado = null;
        if (modalidade == ModalidadeVenda.GarrafaoCompleto && produto.PrecoCompleto is null)
        {
            Console.Write("Preço unitário realmente combinado (ex. 26,00): ");
            // Sem separador de milhares: não interpretar 26.00 como 2600.
            if (!decimal.TryParse(Console.ReadLine(), NumberStyles.AllowDecimalPoint,
                Cultura, out decimal valor) || valor <= 0 || valor > 9999999999.99m ||
                decimal.Round(valor, 2) != valor)
                return;
            negociado = valor;
        }
        var novo = new ItemRascunhoAssistenteDto(id, quantidade, modalidade, negociado);
        if (posicao == r.Itens.Count)
            r.Itens.Add(novo);
        else
            r.Itens[posicao] = novo;
        InvalidarVazios(r);
    }

    private static void InvalidarVazios(RascunhoVendaAssistenteDto r)
    {
        r.VaziosDevolvidos = null;
        r.VaziosPorProduto = null;
        r.ValorRecebidoConfirmado = null;
        // Qualquer mudança no pedido exige confirmar novamente a lista inteira.
        for (int i = 0; i < r.Itens.Count; i++)
            r.Itens[i] = r.Itens[i] with { PrecoConfirmado = null };
    }

    private static void EditarPagamento(RascunhoVendaAssistenteDto r, RevisaoVendaAssistenteDto revisao)
    {
        Console.WriteLine("1 - Dinheiro já recebido");
        Console.WriteLine("2 - Pix já recebido e conferido");
        Console.WriteLine("3 - Fiado (pagamento combinado)");
        Console.WriteLine("4 - Pix pendente (ainda não recebido)");
        Console.WriteLine("0 - Deixar pendente");
        Console.Write("Escolha: ");
        var texto = Console.ReadLine()?.Trim();
        if (texto == "0")
        {
            r.Pagamento = null;
            r.ValorRecebidoConfirmado = null;
            r.Vencimento = null;
            return;
        }
        if (!int.TryParse(texto, out var numero) || !Enum.IsDefined((PagamentoRascunho)numero))
            return;
        var pagamento = (PagamentoRascunho)numero;
        if (pagamento is PagamentoRascunho.DinheiroRecebido or PagamentoRascunho.PixRecebido)
        {
            if (revisao.Total is null)
            {
                Console.WriteLine("Defina o valor do pedido primeiro.");
                return;
            }
            Console.Write($"Você conferiu e recebeu {Dinheiro(revisao.Total)} integralmente? (s/N): ");
            if (Console.ReadLine()?.Trim().Equals("s", StringComparison.OrdinalIgnoreCase) != true)
                return;
        }
        r.Pagamento = pagamento;
        r.ValorRecebidoConfirmado = pagamento is PagamentoRascunho.DinheiroRecebido or PagamentoRascunho.PixRecebido
            ? revisao.Total : null;
        r.Vencimento = null;
        if (pagamento is PagamentoRascunho.Fiado or PagamentoRascunho.PixPendente)
        {
            Console.Write("Data combinada dd/MM/aaaa (Enter se ainda não informada): ");
            if (DateOnly.TryParseExact(Console.ReadLine(), "dd/MM/yyyy", Cultura,
                DateTimeStyles.None, out var data))
                r.Vencimento = data;
        }
    }

    private static void EditarVazios(RascunhoVendaAssistenteDto r, RevisaoVendaAssistenteDto revisao)
    {
        if (revisao.Total is null)
        {
            Console.WriteLine("Defina os itens antes de informar vazios.");
            return;
        }
        var trocas = r.Itens.Where(i => i.Modalidade == ModalidadeVenda.Troca)
            .GroupBy(i => i.ProdutoId!.Value).ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Quantidade!.Value));
        var limite = trocas.Values.Sum();
        Console.Write($"Quantos vazios realmente voltaram? (0 a {limite}): ");
        if (!int.TryParse(Console.ReadLine(), out var quantidade) || quantidade < 0 || quantidade > limite)
            return;
        List<VaziosProdutoDto>? detalhes = null;
        if (quantidade > 0 && quantidade < limite && trocas.Count > 1)
        {
            detalhes = new();
            foreach (var (id, maximo) in trocas)
            {
                var nome = revisao.Itens.FirstOrDefault(i => r.Itens[i.Posicao - 1].ProdutoId == id)?.Produto;
                Console.Write($"Vazios {Seguro(nome)} (0 a {maximo}): ");
                if (!int.TryParse(Console.ReadLine(), out int q) || q < 0 || q > maximo)
                    return;
                detalhes.Add(new() { ProdutoId = id, Quantidade = q });
            }
            if (detalhes.Sum(d => (long)d.Quantidade) != quantidade)
            {
                Console.WriteLine("A soma dos vazios por marca não confere. Nenhuma alteração aplicada.");
                return;
            }
        }
        r.VaziosDevolvidos = quantidade;
        r.VaziosPorProduto = detalhes;
    }

    private static string Dinheiro(decimal? valor) => valor?.ToString("C2", Cultura) ?? "Pendente";
    private static string Seguro(string? texto) => string.IsNullOrWhiteSpace(texto)
        ? "Não informado" : new string(texto.Where(c => !char.IsControl(c)).ToArray());
}
