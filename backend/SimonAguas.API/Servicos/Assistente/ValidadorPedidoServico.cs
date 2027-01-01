using SimonAguas.API.DTOs.Assistente;

namespace SimonAguas.API.Servicos.Assistente;

public sealed class ValidadorPedidoServico
{
    public InterpretacaoPedidoDto Validar(
        InterpretacaoPedidoDto pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);

        var pendencias = new List<string>();

        // Normalização das informações principais.
        pedido.Intencao = NormalizarIntencao(pedido.Intencao);
        pedido.Cliente = Limpar(pedido.Cliente);
        pedido.Telefone = Limpar(pedido.Telefone);
        pedido.Endereco = Limpar(pedido.Endereco);
        pedido.Observacoes = Limpar(pedido.Observacoes);

        pedido.PrevisaoEntrega =
            Limpar(pedido.PrevisaoEntrega);

        pedido.PrevisaoPagamento =
            Limpar(pedido.PrevisaoPagamento);

        pedido.FormaPagamento =
            NormalizarPagamento(pedido.FormaPagamento);

        pedido.SituacaoPagamento =
            NormalizarSituacaoPagamento(
                pedido.SituacaoPagamento);

        pedido.ModalidadeRecebimento =
            NormalizarModalidade(
                pedido.ModalidadeRecebimento);

        pedido.ReferenciaPedidoAnterior =
            NormalizarReferenciaHistorico(
                pedido.ReferenciaPedidoAnterior);

        pedido.Itens ??= new();
        pedido.Alternativas ??= new();
        pedido.PerguntasEsclarecimento ??= new();

        pedido.PerguntasEsclarecimento =
            pedido.PerguntasEsclarecimento
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        if (pedido.ReferenciaPedidoAnterior is not null)
        {
            pedido.ConsultarHistorico = true;
        }

        // Uma previsão não comprova pagamento recebido.
        if (pedido.PrevisaoPagamento is not null &&
            pedido.SituacaoPagamento == "nao_informado")
        {
            pedido.SituacaoPagamento = "prometido";
        }

        // Operações desconhecidas.
        if (pedido.Intencao == "desconhecida")
        {
            pendencias.Add(
                "Identificar a operação solicitada.");

            return Finalizar(pedido, pendencias);
        }

        // Identificação do cliente.
        if (pedido.Cliente is null &&
            pedido.Telefone is null)
        {
            pendencias.Add(
                "Identificar o cliente pelo nome ou telefone.");
        }

        // Novos campos são apenas referências. Valores inválidos impedem escrita.
        pedido.MarcaDevolucao = Limpar(pedido.MarcaDevolucao);
        if (pedido.ValorPagamentoInformado is decimal valor &&
            (valor <= 0 || valor > 9999999999.99m || decimal.Round(valor, 2) != valor))
        {
            pedido.ValorPagamentoInformado = null;
            pedido.PossuiAmbiguidade = true;
        }
        if (pedido.QuantidadeDevolucao is <= 0)
        {
            pedido.QuantidadeDevolucao = null;
            pedido.PossuiAmbiguidade = true;
        }
        pedido.SituacaoDevolucao = NormalizarSituacaoPagamento(pedido.SituacaoDevolucao);

        if (pedido.Intencao is "consultar_dividas" or "consultar_garrafoes" or "devolver_garrafao")
        {
            if (pedido.Alternativas.Count > 0) pedido.PossuiAmbiguidade = true;
            if (pedido.PossuiAmbiguidade)
                pendencias.Add("Esclarecer a operação solicitada.");
            if (pedido.Intencao == "devolver_garrafao")
            {
                pendencias.Add("Localizar e confirmar o empréstimo original.");
                if (pedido.QuantidadeDevolucao is null)
                    pendencias.Add("Informar a quantidade devolvida.");
                pendencias.Add("Confirmar a marca e o recebimento dos garrafões.");
            }
            return Finalizar(pedido, pendencias);
        }

        // Comunicação de pagamento.
        if (pedido.Intencao == "informar_pagamento")
        {
            pendencias.Add(
                "Localizar a venda ou cobrança correspondente.");

            if (pedido.PossuiAmbiguidade ||
                pedido.Alternativas.Count > 0)
            {
                pedido.PossuiAmbiguidade = true;

                pendencias.Add(
                    "Esclarecer as ambiguidades do pagamento.");
            }

            if (pedido.PagamentoParcialInformado)
                pendencias.Add("Pagamentos parciais não são permitidos pelo sistema oficial.");

            pendencias.Add(
                "Verificar o recebimento do pagamento.");

            pendencias.Add(
                "Solicitar confirmação do funcionário.");

            return Finalizar(pedido, pendencias);
        }

        // Cancelamentos e alterações.
        if (pedido.Intencao is
            "cancelar_pedido" or "alterar_pedido")
        {
            pendencias.Add(
                "Localizar o pedido original.");

            pendencias.Add(
                "Verificar se a operação pode ser realizada.");

            pendencias.Add(
                "Solicitar confirmação do funcionário.");

            return Finalizar(pedido, pendencias);
        }

        // Alternativas representam uma decisão pendente.
        if (pedido.Alternativas.Count > 0)
        {
            pedido.PossuiAmbiguidade = true;
        }

        if (pedido.PossuiAmbiguidade)
        {
            pendencias.Add(
                "Esclarecer as ambiguidades do pedido.");

            if (pedido.PerguntasEsclarecimento.Count == 0)
            {
                pedido.PerguntasEsclarecimento.Add(
                    "Qual é a opção desejada pelo cliente?");
            }
        }

        // Histórico de compras.
        if (pedido.ConsultarHistorico)
        {
            pendencias.Add(
                "Consultar o histórico de compras do cliente.");
        }

        // Entrega ou retirada.
        if (pedido.ModalidadeRecebimento is null)
        {
            pendencias.Add(
                "Confirmar se será entrega ou retirada.");
        }

        if (pedido.ModalidadeRecebimento == "entrega")
        {
            if (pedido.Endereco is null)
            {
                pendencias.Add(
                    "Consultar ou informar o endereço de entrega.");
            }
        }

        // Produtos.
        if (pedido.Itens.Count == 0 &&
            !pedido.ConsultarHistorico &&
            !pedido.PossuiAmbiguidade)
        {
            pendencias.Add(
                "Informar os produtos do pedido.");
        }

        ValidarItens(pedido.Itens, pendencias);

        // Validação das alternativas.
        for (int i = 0; i < pedido.Alternativas.Count; i++)
        {
            var alternativa = pedido.Alternativas[i];

            if (alternativa is null)
            {
                pendencias.Add(
                    $"Revisar a alternativa {i + 1}.");

                continue;
            }

            alternativa.Descricao =
                Limpar(alternativa.Descricao);

            alternativa.Endereco =
                Limpar(alternativa.Endereco);

            alternativa.Observacoes =
                Limpar(alternativa.Observacoes);

            alternativa.FormaPagamento =
                NormalizarPagamento(
                    alternativa.FormaPagamento);

            alternativa.ModalidadeRecebimento =
                NormalizarModalidade(
                    alternativa.ModalidadeRecebimento);

            alternativa.Itens ??= new();

            // Normaliza as opções sem exigir
            // informações de alternativas ainda não escolhidas.
            ValidarItens(
                alternativa.Itens,
                new List<string>());
        }

        // Forma de pagamento.
        if (pedido.FormaPagamento is null)
        {
            pendencias.Add(
                "Confirmar a forma de pagamento.");
        }

        // Declaração de pagamento não é confirmação.
        if (pedido.SituacaoPagamento ==
            "declarado_realizado")
        {
            pendencias.Add(
                "Verificar o recebimento do pagamento.");
        }

        return Finalizar(pedido, pendencias);
    }

    private static void ValidarItens(
        List<ItemPedidoDto> itens,
        List<string> pendencias)
    {
        for (int i = 0; i < itens.Count; i++)
        {
            var item = itens[i];

            if (item is null)
            {
                pendencias.Add(
                    $"Revisar o item {i + 1}.");

                continue;
            }

            item.Produto = Limpar(item.Produto);
            item.Observacoes = Limpar(item.Observacoes);

            item.TipoVenda =
                NormalizarTipoVenda(item.TipoVenda);

            var identificacao =
                item.Produto ?? $"Item {i + 1}";

            if (item.PrecoReferenciado is <= 0)
            {
                item.PrecoReferenciado = null;
            }

            if (item.PrecoReferenciado is not null)
            {
                pendencias.Add(
                    $"Consultar produto pelo preço de referência de {identificacao}.");
            }

            if (item.Produto is null &&
                item.PrecoReferenciado is null)
            {
                pendencias.Add(
                    $"Identificar o produto do item {i + 1}.");
            }

            if (item.Quantidade is null ||
                item.Quantidade <= 0)
            {
                item.Quantidade = null;

                pendencias.Add(
                    $"Informar uma quantidade válida para {identificacao}.");
            }

            if (item.TipoVenda is null)
            {
                pendencias.Add(
                    $"Informar se {identificacao} é troca de água ou garrafão completo.");
            }
        }
    }

    private static InterpretacaoPedidoDto Finalizar(
        InterpretacaoPedidoDto pedido,
        List<string> pendencias)
    {
        pedido.InformacoesFaltantes = pendencias
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return pedido;
    }

    private static string? Limpar(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        valor = valor.Trim();

        return valor.ToLowerInvariant() switch
        {
            "null" => null,
            "não informado" => null,
            "não informada" => null,
            "desconhecido" => null,
            "desconhecida" => null,
            "não especificado" => null,
            _ => valor
        };
    }

    private static string NormalizarIntencao(
    string? intencao)
    {
        return Limpar(intencao)?
            .ToLowerInvariant() switch
        {
            "registrar_venda" => "registrar_venda",
            "cancelar_pedido" => "cancelar_pedido",
            "alterar_pedido" => "alterar_pedido",
            "informar_pagamento" => "informar_pagamento",
            "consultar_dividas" => "consultar_dividas",
            "consultar_garrafoes" => "consultar_garrafoes",
            "devolver_garrafao" => "devolver_garrafao",
            _ => "desconhecida"
        };
    }

    private static string? NormalizarPagamento(
        string? pagamento)
    {
        return Limpar(pagamento)?
            .ToLowerInvariant() switch
        {
            "pix" => "pix",
            "dinheiro" => "dinheiro",
            "espécie" => "dinheiro",
            "fiado" => "fiado",
            "na conta" => "fiado",
            "a prazo" => "fiado",
            _ => null
        };
    }

    private static string NormalizarSituacaoPagamento(
        string? situacao)
    {
        return Limpar(situacao)?
            .ToLowerInvariant() switch
        {
            "prometido" => "prometido",
            "declarado_realizado" => "declarado_realizado",
            _ => "nao_informado"
        };
    }

    private static string? NormalizarModalidade(
        string? modalidade)
    {
        return Limpar(modalidade)?
            .ToLowerInvariant() switch
        {
            "entrega" => "entrega",
            "retirada" => "retirada",
            _ => null
        };
    }

    private static string? NormalizarReferenciaHistorico(
        string? referencia)
    {
        return Limpar(referencia)?
            .ToLowerInvariant() switch
        {
            "habitual" => "habitual",
            "ultima_compra" => "ultima_compra",
            "outro" => "outro",
            _ => null
        };
    }

    private static string? NormalizarTipoVenda(
        string? tipo)
    {
        return Limpar(tipo)?
            .ToLowerInvariant() switch
        {
            "troca" => "troca",
            "troca de água" => "troca",
            "recarga" => "troca",
            "garrafão completo" => "garrafao_completo",
            "garrafao_completo" => "garrafao_completo",
            "completo" => "garrafao_completo",
            _ => null
        };
    }
}
