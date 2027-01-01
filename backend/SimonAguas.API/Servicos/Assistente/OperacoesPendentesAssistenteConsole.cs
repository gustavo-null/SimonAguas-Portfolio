using System.Globalization;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

internal static class OperacoesPendentesAssistenteConsole
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");
    private static string Dinheiro(decimal v) => v.ToString("C2", Cultura);
    private static string Seguro(string? v) => new((v ?? "").Where(c => !char.IsControl(c)).ToArray());

    internal static async Task<bool> ExecutarAsync(IServiceProvider servicos, InterpretacaoPedidoDto pedido,
        ClienteConfirmadoDto? cliente, bool permitirGravar)
    {
        if (cliente is null || pedido.PossuiAmbiguidade || (pedido.Alternativas?.Count ?? 0) > 0)
        {
            Console.WriteLine("Confirme um cliente e esclareça a operação primeiro.");
            return true;
        }

        await using var escopo = servicos.CreateAsyncScope();
        var op = escopo.ServiceProvider.GetRequiredService<OperacoesPendentesAssistenteServico>();
        if (!await op.ClienteValidoAsync(cliente))
        {
            Console.WriteLine("O cadastro mudou. Confirme o cliente novamente.");
            return true;
        }

        Console.WriteLine($"Cliente confirmado: {Seguro(cliente.Nome)}");
        if (pedido.Intencao is "consultar_dividas" or "informar_pagamento")
        {
            var contas = await op.ContasAsync(cliente.Id);
            Console.WriteLine("=== CONTAS EM ABERTO ===");
            foreach (var c in contas)
                Console.WriteLine($"Conta ID {c.Id} | Venda {c.VendaId} | {Seguro(c.TipoPendencia)} | saldo {Dinheiro(c.SaldoPendente)} | vencimento {c.DataVencimento?.ToString("dd/MM/yyyy") ?? "Não informado"}");
            Console.WriteLine($"Total pendente: {Dinheiro(contas.Sum(c => c.SaldoPendente))}");
            if (pedido.Intencao == "consultar_dividas" || contas.Count == 0 || !permitirGravar)
            {
                Console.WriteLine("Somente consulta. Nenhum pagamento foi registrado.");
                return true;
            }
            if (pedido.PagamentoParcialInformado || pedido.SituacaoPagamento != "declarado_realizado")
            {
                Console.WriteLine(pedido.PagamentoParcialInformado
                    ? "Pagamento parcial bloqueado: é necessário quitar uma conta integralmente."
                    : "Pagamento não realizado. Nenhuma baixa será feita.");
                return true;
            }
            Console.Write("Digite o ID da CONTA que foi paga (Enter cancela): ");
            if (!int.TryParse(Console.ReadLine(), out var idConta)) return true;
            var conta = contas.SingleOrDefault(c => c.Id == idConta);
            if (conta is null) { Console.WriteLine("Conta inválida."); return true; }
            Console.Write($"Valor efetivamente recebido (saldo {Dinheiro(conta.SaldoPendente)}): ");
            if (!decimal.TryParse(Console.ReadLine(), NumberStyles.AllowDecimalPoint, Cultura, out var valor))
                return true;
            Console.Write("Forma recebida: 1 - Dinheiro | 2 - Pix: ");
            if (!int.TryParse(Console.ReadLine(), out var f) || !Enum.IsDefined((FormaPagamento)f))
                return true;
            var forma = (FormaPagamento)f;
            var erro = RegrasOperacoesPendentesAssistente.ConferirPagamento(pedido, cliente, conta, valor, forma);
            if (erro is not null) { Console.WriteLine(erro); return true; }
            Console.WriteLine($"Quitar conta {conta.Id} (venda {conta.VendaId}) de {Seguro(cliente.Nome)}: {Dinheiro(valor)} via {forma}.");
            Console.Write("O pagamento foi realmente recebido? Digite RECEBIDO para confirmar ou Enter para cancelar: ");
            if (Console.ReadLine()?.Trim() != "RECEBIDO")
            {
                Console.WriteLine("Pagamento descartado.");
                return true;
            }
            var chave = Guid.NewGuid();
            Console.WriteLine($"Identificador da operação: {chave}");
            try
            {
                await using var escrita = servicos.CreateAsyncScope();
                var resultado = await escrita.ServiceProvider.GetRequiredService<OperacoesPendentesAssistenteServico>()
                    .PagarAsync(pedido, cliente, conta, valor, forma, chave);
                Console.WriteLine(resultado.Pagamento is null
                    ? $"Pagamento bloqueado: {Seguro(resultado.Erro)}"
                    : $"PAGAMENTO REGISTRADO — ID {resultado.Pagamento.Id} | {Dinheiro(resultado.Pagamento.Valor)}");
                return true;
            }
            catch (Exception)
            {
                Console.WriteLine("Resultado incerto. Consulte o identificador da operação no banco antes de tentar novamente.");
                return false;
            }
        }

        var garrafoes = await op.EmprestimosAsync(cliente.Id);
        Console.WriteLine("=== GARRAFÕES PENDENTES ===");
        foreach (var e in garrafoes)
            Console.WriteLine($"Empréstimo ID {e.Id} | {Seguro(e.NomeProduto)} | venda {e.VendaId?.ToString() ?? "anotação"} | saldo {e.Saldo}");
        Console.WriteLine($"Total de garrafões pendentes: {garrafoes.Sum(e => (long)e.Saldo)}");
        if (pedido.Intencao == "consultar_garrafoes" || garrafoes.Count == 0 || !permitirGravar)
        {
            Console.WriteLine("Somente consulta. Nenhuma devolução foi registrada.");
            return true;
        }
        if (pedido.SituacaoDevolucao != "declarado_realizado")
        {
            Console.WriteLine("Devolução ainda não realizada. Nenhuma baixa será feita.");
            return true;
        }

        Console.Write("ID do empréstimo que recebeu garrafões (Enter cancela): ");
        if (!int.TryParse(Console.ReadLine(), out var idEmprestimo)) return true;
        var escolhido = garrafoes.SingleOrDefault(e => e.Id == idEmprestimo);
        if (escolhido is null) { Console.WriteLine("Empréstimo inválido."); return true; }
        Console.Write($"Quantidade de {Seguro(escolhido.NomeProduto)} realmente devolvida (até {escolhido.Saldo}): ");
        if (!int.TryParse(Console.ReadLine(), out var quantidade)) return true;
        var erroDevolucao = RegrasOperacoesPendentesAssistente.ConferirDevolucao(pedido, cliente, escolhido, quantidade);
        if (erroDevolucao is not null) { Console.WriteLine(erroDevolucao); return true; }

        Console.WriteLine($"Devolver {quantidade} de {Seguro(escolhido.NomeProduto)} de {Seguro(cliente.Nome)}, empréstimo {escolhido.Id}. Saldo após baixa: {escolhido.Saldo - quantidade}.");
        Console.Write("Confirme a marca e os garrafões recebidos: digite DEVOLVIDO ou Enter para cancelar: ");
        if (Console.ReadLine()?.Trim() != "DEVOLVIDO")
        {
            Console.WriteLine("Devolução descartada.");
            return true;
        }
        var idOperacao = Guid.NewGuid();
        Console.WriteLine($"Identificador da operação: {idOperacao}");
        try
        {
            await using var escrita = servicos.CreateAsyncScope();
            var resultado = await escrita.ServiceProvider.GetRequiredService<OperacoesPendentesAssistenteServico>()
                .DevolverAsync(pedido, cliente, escolhido, quantidade, idOperacao);
            Console.WriteLine(resultado.Codigo is 200 or 201
                ? $"DEVOLUÇÃO REGISTRADA — empréstimo ID {resultado.EmprestimoId}."
                : $"Devolução bloqueada: {Seguro(resultado.Erro)}");
            return true;
        }
        catch (Exception)
        {
            Console.WriteLine("Resultado incerto. Consulte o identificador da operação no banco antes de tentar novamente.");
            return false;
        }
    }
}
