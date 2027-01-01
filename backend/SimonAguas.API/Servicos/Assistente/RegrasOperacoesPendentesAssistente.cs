using System.Globalization;
using System.Text;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.ContasReceber;
using SimonAguas.API.DTOs.Emprestimos;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

public static class RegrasOperacoesPendentesAssistente
{
    public static bool IntencaoSuportada(string? intencao) => intencao is
        "informar_pagamento" or "consultar_dividas" or "consultar_garrafoes" or "devolver_garrafao";

    public static string? ConferirPagamento(InterpretacaoPedidoDto pedido, ClienteConfirmadoDto cliente,
        ContaReceberDto conta, decimal valor, FormaPagamento forma)
    {
        if (pedido.Intencao != "informar_pagamento" || pedido.PossuiAmbiguidade ||
            (pedido.Alternativas?.Count ?? 0) != 0)
            return "Esclareça a operação antes de registrar.";
        if (pedido.PagamentoParcialInformado)
            return "O sistema não aceita pagamentos parciais.";
        if (pedido.SituacaoPagamento != "declarado_realizado")
            return "Promessa ou pagamento não informado não é recebimento.";
        if (conta.ClienteId != cliente.Id || conta.NomeCliente != cliente.Nome ||
            conta.Id <= 0 || conta.VendaId <= 0 || conta.SaldoPendente <= 0)
            return "Conta não pertence ao cliente confirmado ou já foi quitada.";
        if (valor <= 0 || valor > 9999999999.99m || decimal.Round(valor, 2) != valor ||
            valor != conta.SaldoPendente)
            return "Informe o saldo integral da conta, sem exceder o valor devido.";
        if (pedido.ValorPagamentoInformado.HasValue && pedido.ValorPagamentoInformado != valor)
            return "O valor declarado na mensagem é diferente. Esclareça antes de registrar.";
        if (!Enum.IsDefined(forma) ||
            (pedido.FormaPagamento is "pix" && forma != FormaPagamento.Pix) ||
            (pedido.FormaPagamento is "dinheiro" && forma != FormaPagamento.Dinheiro) ||
            pedido.FormaPagamento == "fiado")
            return "A forma de recebimento não confere.";
        return null;
    }

    public static string? ConferirDevolucao(InterpretacaoPedidoDto pedido, ClienteConfirmadoDto cliente,
        EmprestimoDto emprestimo, int quantidade)
    {
        if (pedido.Intencao != "devolver_garrafao" || pedido.PossuiAmbiguidade ||
            (pedido.Alternativas?.Count ?? 0) != 0)
            return "Esclareça a devolução antes de registrar.";
        if (pedido.SituacaoDevolucao != "declarado_realizado")
            return "Promessa de devolução não é garrafão recebido.";
        if (emprestimo.ClienteId != cliente.Id || emprestimo.NomeCliente != cliente.Nome ||
            emprestimo.Id <= 0 || emprestimo.ProdutoId <= 0 || emprestimo.Saldo <= 0)
            return "Empréstimo não pertence ao cliente ou está encerrado.";
        if (quantidade <= 0 || quantidade > emprestimo.Saldo)
            return "Quantidade fora do saldo pendente deste empréstimo.";
        if (pedido.QuantidadeDevolucao.HasValue && pedido.QuantidadeDevolucao != quantidade)
            return "Quantidade diferente da declarada. Esclareça antes de registrar.";
        if (!string.IsNullOrWhiteSpace(pedido.MarcaDevolucao) &&
            Normalizar(pedido.MarcaDevolucao) != Normalizar(emprestimo.NomeProduto))
            return "A marca declarada é diferente da marca do empréstimo. Confira os dados.";
        return null;
    }

    private static string Normalizar(string s) =>
        new string(s.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark &&
                char.IsLetterOrDigit(c)).Select(char.ToLowerInvariant).ToArray());
}
