using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SimonAguas.API.DTOs.Assistente;

namespace SimonAguas.API.Servicos.Assistente;

// Apenas o construtor interno pode criar uma prévia autorizável.
// A mensagem externa é reconstruída a partir de modelos fixos, nunca do OCR.
public sealed class PreviaComercialOcrAssistente
{
    internal PreviaComercialOcrAssistente(
        string mensagem,
        string produto,
        int quantidade,
        string? tipo,
        string? recebimento,
        string? forma,
        string? previsao,
        int? vazios,
        string? cliente,
        string? telefone,
        string? endereco)
    {
        MensagemComercial = mensagem;
        Produto = produto;
        Quantidade = quantidade;
        TipoVenda = tipo;
        Recebimento = recebimento;
        FormaPagamento = forma;
        PrevisaoPagamento = previsao;
        VaziosDeclarados = vazios;
        ClienteLocal = cliente;
        TelefoneLocal = telefone;
        EnderecoLocal = endereco;
    }

    public string MensagemComercial { get; }
    public string Produto { get; }
    public int Quantidade { get; }
    public string? TipoVenda { get; }
    public string? Recebimento { get; }
    public string? FormaPagamento { get; }
    public string? PrevisaoPagamento { get; }
    public int? VaziosDeclarados { get; }
    public string? ClienteLocal { get; }
    public string? TelefoneLocal { get; }
    public string? EnderecoLocal { get; }

    public int? EmprestimoPrevisto =>
        TipoVenda == "troca" && VaziosDeclarados.HasValue
            ? Quantidade - VaziosDeclarados.Value
            : null;
}

public sealed class PreparacaoComercialOcrAssistente
{
    private const string Numero =
        @"(?:[0-9]{1,3}|zero|um|uma|dois|duas|tres|quatro|cinco|seis|sete|oito|nove|dez)";

    private static readonly Regex SaudacaoInicial = Padrao(
        @"^(?:(?:oi|ola|opa|e ai)[, ]+)?(?:bom dia|boa tarde|boa noite)(?:[, ]+tudo bem)?(?:[,! ]+|$)|^(?:oi|ola|opa|e ai)(?:[,! ]+|$)");

    // Aceita linguagem comum de novos pedidos sem inventar marca ou modalidade.
    // A localização informal é um identificador protegido; não é texto da IA.
    private static readonly Regex Pedido = Padrao(
        $@"^(?:manda|mande|quero|preciso de|gostaria de|queria|me manda|me mande|pode mandar|poderia mandar|pode enviar|poderia enviar) (?<q>{Numero}) (?:(?:gal(?:ao|oes)|garraf(?:ao|oes))(?: de)? )?(?<marca>demoagua|testeagua|aguas?)(?<tipo> de troca| de recarga| com o garrafao| completos?)?(?: pra mim| para mim| ai)?(?<entrega> aqui pra casa| aqui para casa| pra minha casa| para minha casa|(?:,? para entregar|,? pra entregar)(?: aqui)?(?: em (?<endereco>\[endereco_[0-9]{{2,4}}\])| (?:na|no) (?<endereco>\[endereco_[0-9]{{2,4}}\])| na minha loja| na minha casa| no meu trabalho)?)?(?:,? por favor)?\z");

    private static readonly Regex Correcao = Padrao(
        $@"^(?:(?:ah|alias),? )?(?:manda|mande) (?:so )?(?<q>{Numero}) em vez de (?<ant>{Numero})(?:, viu)?$");

    private static readonly Regex Pagamento = Padrao(
        @"^(?:(?<antes>amanha|hoje) (?:eu )?)?(?:vou pagar|pago|eu pago) (?:no |em )?(?<forma>pix|dinheiro)(?: (?<depois>amanha|hoje))?$");

    private static readonly Regex Vazios = Padrao(
        $@"^vou devolver (?:so |apenas )?(?:(?:o|os) )?(?<q>{Numero}) (?:garraf(?:ao|oes) )?vazios?(?<outro>, o outro fico devendo)?$");

    private static readonly Regex PagamentoComDevolucao = Padrao(
        @"^(?<pagamento>.+?) e (?:vou )?devolver (?<vazios>.+)$");

    // Segmenta apenas o texto que já passou pela proteção dos dados.
    // Não separa vírgulas, conjunções genéricas ou pontos dentro de palavras.
    private static readonly Regex SeparadorFrases = Padrao(
        @"[\r\n]+|[.!?;]+(?=\s|$)");

    private static readonly Regex Identificador = Padrao(
        @"^(?:(?:aqui e|meu nome e) (?<cliente>\[cliente_[0-9]{2,4}\])|(?:telefone|contato) (?<telefone>\[telefone_[0-9]{2,4}\])|entrega (?:na|no|em|para) (?<endereco>\[endereco_[0-9]{2,4}\]))$");

    private static Regex Padrao(string expressao) =>
        new(
            expressao,
            RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(200));

    public PreviaComercialOcrAssistente Preparar(
        ResultadoProtecaoDadosAssistente protecao)
    {
        ArgumentNullException.ThrowIfNull(protecao);

        if (string.IsNullOrWhiteSpace(protecao.TextoProtegido) ||
            protecao.TextoProtegido.Length > 4000)
        {
            throw new InvalidDataException(
                "Texto protegido vazio ou acima do limite de 4000 caracteres.");
        }

        var linhas = SeparadorFrases.Split(protecao.TextoProtegido)
            .Select(linha => linha.Trim())
            .Where(linha => linha.Length != 0)
            .ToList();

        VerificarLimiteFrases(linhas.Count);

        var frases = new List<string>();

        string? produto = null;
        string? tipo = null;
        string? recebimento = null;
        string? forma = null;
        string? previsao = null;

        string? cliente = null;
        string? telefone = null;
        string? endereco = null;

        int? quantidade = null;
        int? vazios = null;

        for (int i = 0; i < linhas.Count; i++)
        {
            string linha = Normalizar(linhas[i])
                .TrimEnd('.', '!', '?', ',');

            // Remove somente saudações reconhecidas no início da linha.
            // Não descarta informações comerciais desconhecidas.
            linha = SaudacaoInicial
                .Replace(linha, "", 1)
                .Trim();

            if (string.IsNullOrWhiteSpace(linha))
                continue;

            // O OCR pode quebrar a frase do garrafão em duas linhas.
            if (linha.EndsWith(", o outro", StringComparison.Ordinal) &&
                i + 1 < linhas.Count &&
                Normalizar(linhas[i + 1])
                    .TrimEnd('.', '!', '?') == "fico devendo")
            {
                linha += " fico devendo";
                i++;
            }

            if (linha is "oi" or "ola" or "opa" or
                "bom dia" or "boa tarde" or "boa noite" or
                "oi bom dia, tudo bem" or "oi, bom dia" or
                "tudo bem")
            {
                continue;
            }

            // Uma quebra de linha do OCR pode separar a solicitação da entrega.
            // Junta somente se a frase completa corresponder à gramática segura.
            if (i + 1 < linhas.Count &&
                (linha.EndsWith(" para", StringComparison.Ordinal) ||
                 linha.EndsWith(" pra", StringComparison.Ordinal) ||
                 Pedido.IsMatch(linha)))
            {
                var seguinte = Normalizar(linhas[i + 1])
                    .TrimEnd('.', '!', '?', ',');
                if ((seguinte.StartsWith("entregar ", StringComparison.Ordinal) ||
                     seguinte.StartsWith("para entregar", StringComparison.Ordinal) ||
                     seguinte.StartsWith("pra entregar", StringComparison.Ordinal)) &&
                    Pedido.IsMatch(linha + " " + seguinte))
                {
                    linha += " " + seguinte;
                    i++;
                }
            }

            // Divide a combinação específica de promessa de pagamento e
            // devolução somente quando ambas as partes são reconhecidas.
            // A devolução ainda passa por todas as validações locais.
            var combinado = PagamentoComDevolucao.Match(linha);

            if (combinado.Success)
            {
                var promessa = combinado.Groups["pagamento"].Value;
                var devolucaoCombinada =
                    "vou devolver " + combinado.Groups["vazios"].Value;

                if (Pagamento.IsMatch(promessa) &&
                    Vazios.IsMatch(devolucaoCombinada))
                {
                    VerificarLimiteFrases(linhas.Count + 1);
                    linhas[i] = promessa;
                    linhas.Insert(i + 1, devolucaoCombinada);
                    linha = promessa;
                }
            }

            // Identificação local do cliente, telefone e endereço.
            var id = Identificador.Match(linha);

            if (id.Success)
            {
                if (id.Groups["cliente"].Success)
                {
                    cliente = Unico(
                        cliente,
                        Local(
                            protecao,
                            id.Groups["cliente"].Value,
                            "CLIENTE"));
                }
                else if (id.Groups["telefone"].Success)
                {
                    telefone = Unico(
                        telefone,
                        Local(
                            protecao,
                            id.Groups["telefone"].Value,
                            "TELEFONE"));
                }
                else
                {
                    endereco = Unico(
                        endereco,
                        Local(
                            protecao,
                            id.Groups["endereco"].Value,
                            "ENDERECO"));

                    recebimento = Unico(recebimento, "entrega");

                    frases.Add("Quero entrega.");
                }

                continue;
            }

            // Reconhecimento do pedido comercial.
            var pedido = Pedido.Match(linha);

            if (pedido.Success)
            {
                if (quantidade.HasValue)
                {
                    throw new InvalidDataException(
                        "Mais de uma solicitação inicial: separe os pedidos ou confirme a correção.");
                }

                quantidade = LerNumero(
                    pedido.Groups["q"].Value,
                    false);

                produto = pedido.Groups["marca"].Value switch
                {
                    "demoagua" => "Demoágua",
                    "testeagua" => "Testeágua",
                    _ => "água"
                };

                string modo = pedido.Groups["tipo"].Value;

                if (modo is " de troca" or " de recarga")
                {
                    tipo = Unico(tipo, "troca");
                }
                else if (modo.Length != 0)
                {
                    tipo = Unico(tipo, "garrafao_completo");
                }

                frases.Add($"Quero {quantidade.Value} {produto}.");

                if (tipo is not null)
                    frases.Add(FraseTipo(tipo));

                // A intenção de entrega é reconhecida, mas o endereço
                // informal continua local e precisa de confirmação do operador.
                if (pedido.Groups["entrega"].Success)
                {
                    recebimento = Unico(recebimento, "entrega");

                    if (pedido.Groups["endereco"].Success)
                    {
                        endereco = Unico(endereco, Local(
                            protecao, pedido.Groups["endereco"].Value, "ENDERECO"));
                    }

                    frases.Add("Quero entrega.");
                }

                continue;
            }

            // Correção explícita da quantidade.
            var correcao = Correcao.Match(linha);

            if (correcao.Success)
            {
                int nova = LerNumero(
                    correcao.Groups["q"].Value,
                    false);

                int anterior = LerNumero(
                    correcao.Groups["ant"].Value,
                    false);

                if (!quantidade.HasValue ||
                    quantidade.Value != anterior ||
                    vazios.HasValue)
                {
                    throw new InvalidDataException(
                        "Correção de quantidade não corresponde ao pedido atual.");
                }

                frases.Add(
                    $"Aliás, manda {nova} em vez de {anterior}.");

                quantidade = nova;

                continue;
            }

            // Modalidade da venda.
            if (linha is "e so a troca da agua" or
                "de troca" or "troca" or "recarga")
            {
                tipo = Unico(tipo, "troca");

                frases.Add(FraseTipo(tipo));

                continue;
            }

            if (linha is "garrafao completo" or
                "com o garrafao" or "completo")
            {
                tipo = Unico(tipo, "garrafao_completo");

                frases.Add(FraseTipo(tipo));

                continue;
            }

            // Entrega ou retirada.
            if (linha is "entrega" or "entregar" or "quero entrega")
            {
                recebimento = Unico(recebimento, "entrega");

                frases.Add("Quero entrega.");

                continue;
            }

            if (linha is "retirada" or "quero retirada" or
                "vou buscar ai" or
                "vou retirar no local")
            {
                recebimento = Unico(recebimento, "retirada");

                frases.Add("Vou retirar no local.");

                continue;
            }

            // Forma e previsão de pagamento.
            var pagamento = Pagamento.Match(linha);

            if (pagamento.Success)
            {
                if (forma is not null)
                {
                    throw new InvalidDataException(
                        "Mais de uma informação de pagamento: revise o pedido.");
                }

                forma = pagamento.Groups["forma"].Value == "pix"
                    ? "pix"
                    : "dinheiro";

                var antes = pagamento.Groups["antes"].Value;
                var depois = pagamento.Groups["depois"].Value;

                if (antes.Length > 0 &&
                    depois.Length > 0 &&
                    antes != depois)
                {
                    throw new InvalidDataException(
                        "Previsões de pagamento conflitantes.");
                }

                previsao = (antes.Length > 0 ? antes : depois) switch
                {
                    "amanha" => "amanhã",
                    "hoje" => "hoje",
                    _ => null
                };

                frases.Add(
                    $"Vou pagar {(forma == "pix" ? "no Pix" : "em dinheiro")}" +
                    $"{(previsao is null ? "" : " " + previsao)}.");

                continue;
            }

            // Garrafões vazios declarados pelo cliente.
            var devolucao = Vazios.Match(linha);

            if (devolucao.Success)
            {
                if (vazios.HasValue || !quantidade.HasValue)
                {
                    throw new InvalidDataException(
                        "Revise os vazios de um único pedido.");
                }

                vazios = LerNumero(
                    devolucao.Groups["q"].Value,
                    true);

                if (devolucao.Groups["outro"].Success &&
                    quantidade.Value - vazios.Value != 1)
                {
                    throw new InvalidDataException(
                        "A quantidade de vazios não corresponde ao garrafão mencionado.");
                }

                // A contagem permanece local.
                // Não confundir com devolução anterior.
                continue;
            }

            // Qualquer conteúdo desconhecido permanece bloqueado.
            throw new InvalidDataException(
                $"Instrução {i + 1} não reconhecida. Corrija ou retire apenas o que não fizer parte do pedido.");
        }

        // Validações finais.
        if (produto is null || !quantidade.HasValue)
        {
            throw new InvalidDataException(
                "Nenhum novo pedido reconhecido.");
        }

        if (vazios.HasValue &&
            (tipo != "troca" || vazios.Value > quantidade.Value))
        {
            throw new InvalidDataException(
                "Revise a modalidade e a quantidade de vazios.");
        }

        if (endereco is not null && recebimento != "entrega")
        {
            throw new InvalidDataException(
                "Endereço incompatível com a modalidade.");
        }

        // Dados pessoais e texto livre nunca entram nesta mensagem.
        return new PreviaComercialOcrAssistente(
            string.Join("\n", frases),
            produto,
            quantidade.Value,
            tipo,
            recebimento,
            forma,
            previsao,
            vazios,
            cliente,
            telefone,
            endereco);
    }

    private static void VerificarLimiteFrases(int quantidade)
    {
        if (quantidade > 40)
        {
            throw new InvalidDataException(
                "Revise apenas um pedido por vez (até 40 instruções).");
        }
    }

    private static string FraseTipo(string tipo) =>
        tipo == "troca"
            ? "É só a troca da água."
            : "É água com o garrafão completo.";

    private static string Unico(string? anterior, string novo)
    {
        if (anterior is not null && anterior != novo)
        {
            throw new InvalidDataException(
                "Informações conflitantes ou mais de um cliente/endereço.");
        }

        return novo;
    }

    private static string Local(
        ResultadoProtecaoDadosAssistente protecao,
        string id,
        string tipo)
    {
        var dados = protecao.DadosProtegidos
            .Where(d =>
                d.Tipo == tipo &&
                d.Identificador.Equals(
                    id,
                    StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (dados.Length != 1 ||
            string.IsNullOrWhiteSpace(dados[0].ValorOriginal))
        {
            throw new InvalidDataException(
                "Identificador protegido inválido. Revise o texto local.");
        }

        return dados[0].ValorOriginal;
    }

    private static int LerNumero(string valor, bool aceitarZero)
    {
        int numero = valor switch
        {
            "zero" => 0,
            "um" or "uma" => 1,
            "dois" or "duas" => 2,
            "tres" => 3,
            "quatro" => 4,
            "cinco" => 5,
            "seis" => 6,
            "sete" => 7,
            "oito" => 8,
            "nove" => 9,
            "dez" => 10,

            _ => int.TryParse(
                valor,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out int n)
                    ? n
                    : -1
        };

        if (numero < (aceitarZero ? 0 : 1) || numero > 100)
        {
            throw new InvalidDataException(
                "Quantidade fora do limite de teste (0 a 100, venda maior que zero).");
        }

        return numero;
    }

    private static string Normalizar(string valor)
    {
        var normalizado = new string(
            valor.Trim()
                .ToLowerInvariant()
                .Normalize(NormalizationForm.FormD)
                .Where(c =>
                    CharUnicodeInfo.GetUnicodeCategory(c) !=
                    UnicodeCategory.NonSpacingMark)
                .ToArray())
            .Normalize(NormalizationForm.FormC);

        // Normaliza espaços repetidos comuns em mensagens e OCR.
        return Regex.Replace(
            normalizado,
            @"\s+",
            " ",
            RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(200));
    }
}

public sealed class InterpretacaoOcrAssistenteServico
{
    private readonly InterpretacaoPedidoServico _interpretador;

    public InterpretacaoOcrAssistenteServico(
        InterpretacaoPedidoServico interpretador)
    {
        _interpretador = interpretador
            ?? throw new ArgumentNullException(nameof(interpretador));
    }

    public async Task<InterpretacaoPedidoDto> InterpretarAsync(
        PreviaComercialOcrAssistente previa,
        bool autorizacaoExplicita,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(previa);

        if (!autorizacaoExplicita)
        {
            throw new InvalidOperationException(
                "Envio não autorizado.");
        }

        var pedido = await _interpretador.InterpretarAsync(
            previa.MensagemComercial,
            token);

        // A resposta da IA é apenas uma sugestão.
        // Rejeita alterações dos fatos comerciais verificados localmente.
        if (pedido.Intencao != "registrar_venda" ||
            pedido.PossuiAmbiguidade ||
            pedido.Alternativas.Count != 0 ||
            pedido.Itens.Count != 1 ||
            pedido.Itens[0] is null ||
            !ProdutoIgual(pedido.Itens[0].Produto, previa.Produto) ||
            pedido.Itens[0].Quantidade != previa.Quantidade ||
            pedido.Itens[0].TipoVenda != previa.TipoVenda ||
            pedido.Itens[0].PrecoReferenciado is not null ||
            pedido.ModalidadeRecebimento != previa.Recebimento ||
            pedido.FormaPagamento != previa.FormaPagamento ||
            pedido.SituacaoPagamento !=
                (previa.FormaPagamento is null
                    ? "nao_informado"
                    : "prometido") ||
            !string.Equals(
                pedido.PrevisaoPagamento,
                previa.PrevisaoPagamento,
                StringComparison.OrdinalIgnoreCase) ||
            pedido.PagamentoParcialInformado ||
            pedido.ValorPagamentoInformado is not null ||
            pedido.ConsultarHistorico ||
            pedido.UsarEnderecoCadastrado ||
            pedido.PrevisaoEntrega is not null ||
            pedido.QuantidadeDevolucao is not null ||
            pedido.MarcaDevolucao is not null ||
            pedido.SituacaoDevolucao != "nao_informado")
        {
            throw new InvalidOperationException(
                "Interpretação diverge da prévia comercial. Nenhuma operação será realizada.");
        }

        // Reconstrução local.
        // Não confiar em nomes, endereços ou observações inventados.
        var resultado = new InterpretacaoPedidoDto
        {
            Intencao = "registrar_venda",

            Cliente = previa.ClienteLocal,

            Telefone = previa.TelefoneLocal,

            Endereco = previa.EnderecoLocal,

            Itens = new()
            {
                new()
                {
                    Produto = previa.Produto,
                    Quantidade = previa.Quantidade,
                    TipoVenda = previa.TipoVenda
                }
            },

            ModalidadeRecebimento = previa.Recebimento,

            FormaPagamento = previa.FormaPagamento,

            SituacaoPagamento = pedido.SituacaoPagamento,

            PrevisaoPagamento = previa.PrevisaoPagamento,

            Observacoes = previa.VaziosDeclarados.HasValue
                ? $"Vazios declarados para esta venda: {previa.VaziosDeclarados.Value}. Confirmar recebimento físico."
                : null
        };

        return new ValidadorPedidoServico().Validar(resultado);
    }

    private static bool ProdutoIgual(string? valor, string esperado)
    {
        static string Limpar(string? s) =>
            new string(
                (s ?? "")
                    .Trim()
                    .ToLowerInvariant()
                    .Normalize(NormalizationForm.FormD)
                    .Where(c =>
                        CharUnicodeInfo.GetUnicodeCategory(c) !=
                        UnicodeCategory.NonSpacingMark)
                    .ToArray());

        var a = Limpar(valor);
        var b = Limpar(esperado);

        return a == b || (b == "agua" && a == "aguas");
    }
}
