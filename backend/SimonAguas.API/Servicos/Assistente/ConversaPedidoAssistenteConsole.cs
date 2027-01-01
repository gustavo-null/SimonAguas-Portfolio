using SimonAguas.API.DTOs.Assistente;

namespace SimonAguas.API.Servicos.Assistente;

internal static class ConversaPedidoAssistenteConsole
{
    internal static async Task<(InterpretacaoPedidoDto? Pedido, bool Encerrar)> ExecutarAsync(
        InterpretacaoPedidoServico interprete, string primeiraMensagem, InterpretacaoPedidoDto pedido)
    {
        using var memoria = new MemoriaPedidoAssistente(interprete, primeiraMensagem, pedido);

        Console.WriteLine("=== CONVERSA DO PEDIDO (SEM GRAVAÇÃO) ===");
        while (true)
        {
            var atual = memoria.Atual;
            if (atual is null)
            {
                Console.WriteLine("Conversa expirada. Envie novamente o pedido completo.");
                return (null, false);
            }
            Mostrar(atual, memoria.QuantidadeMensagens);
            Console.WriteLine("Digite uma informação complementar ou uma correção.");
            Console.WriteLine("Enter: revisar e confirmar dados | NOVO: descartar | SAIR: encerrar.");
            Console.Write("> ");
            var complemento = Console.ReadLine()?.Trim();
            if (complemento is null || complemento.Equals("sair", StringComparison.OrdinalIgnoreCase))
                return (null, true);
            if (complemento.Equals("novo", StringComparison.OrdinalIgnoreCase) ||
                complemento.Equals("descartar", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Conversa descartada. Nenhuma operação registrada.");
                return (null, false);
            }
            if (complemento.Length == 0)
            {
                var final = memoria.Concluir();
                if (final is not null)
                    return (final, false);
                if (memoria.Encerrada)
                {
                    Console.WriteLine("Conversa expirada. Envie um novo pedido.");
                    return (null, false);
                }
                Console.WriteLine("Resolva as alternativas e dúvidas antes de continuar.");
                continue;
            }
            try
            {
                Console.WriteLine("Interpretando complemento...");
                var erro = await memoria.ComplementarAsync(complemento);
                if (erro is not null)
                {
                    Console.WriteLine(erro);
                    return (null, false);
                }
            }
            catch (Exception)
            {
                Console.WriteLine("Não foi possível interpretar a correção. O rascunho foi descartado para evitar gravar dados antigos; envie novamente o pedido completo.");
                return (null, false);
            }
        }
    }

    private static string Seguro(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? "Não informado" :
            new string(texto.Where(c => !char.IsControl(c)).ToArray());

    private static void Mostrar(InterpretacaoPedidoDto atual, int mensagens)
    {
        Console.WriteLine();
        Console.WriteLine($"--- PEDIDO ATUAL ({mensagens}/{MemoriaPedidoAssistente.MaximoMensagens} mensagens) ---");
        Console.WriteLine($"Cliente: {Seguro(atual.Cliente)}");
        Console.WriteLine($"Telefone: {Seguro(atual.Telefone)}");
        Console.WriteLine($"Recebimento: {Seguro(atual.ModalidadeRecebimento)}");
        Console.WriteLine($"Endereço: {Seguro(atual.Endereco)}");
        if (atual.UsarEnderecoCadastrado)
            Console.WriteLine("Referência ao endereço cadastrado (a conferir).");
        if (atual.Itens.Count == 0) Console.WriteLine("Produtos ainda não definidos.");
        foreach (var item in atual.Itens)
        {
            if (item is null) continue;
            Console.WriteLine($"- {item.Quantidade?.ToString() ?? "?"} x {Seguro(item.Produto)} | {Seguro(item.TipoVenda)} | preço referido: {item.PrecoReferenciado?.ToString("0.00") ?? "não informado"}");
        }
        Console.WriteLine($"Pagamento declarado: {Seguro(atual.FormaPagamento)} / {Seguro(atual.SituacaoPagamento)}");
        if (!string.IsNullOrWhiteSpace(atual.PrevisaoPagamento))
            Console.WriteLine($"Previsão: {Seguro(atual.PrevisaoPagamento)}");
        Console.WriteLine($"Ambiguidade: {(atual.PossuiAmbiguidade ? "Sim" : "Não")}");
        foreach (var pergunta in atual.PerguntasEsclarecimento)
            Console.WriteLine($"Pergunta: {Seguro(pergunta)}");
        foreach (var pendencia in atual.InformacoesFaltantes)
            Console.WriteLine($"- {Seguro(pendencia)}");
        if (!string.IsNullOrWhiteSpace(atual.Observacoes))
            Console.WriteLine($"Observações: {Seguro(atual.Observacoes)}");
        Console.WriteLine("A memória contém somente as mensagens deste pedido. Preços e cadastros serão consultados na revisão.");
    }
}
