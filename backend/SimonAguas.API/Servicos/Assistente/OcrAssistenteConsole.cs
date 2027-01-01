using System.Text;
using SimonAguas.API.DTOs.Assistente;

namespace SimonAguas.API.Servicos.Assistente;

public sealed class OcrAssistenteConsole
{
    private readonly ServicoOcrAssistente _ocr = new();
    private readonly LimpezaTextoOcrAssistente _limpeza = new();
    private readonly ProtecaoDadosAssistente _protecao = new();
    private readonly PreparacaoComercialOcrAssistente _preparacao = new();
    private readonly InterpretacaoOcrAssistenteServico? _interpretacao;

    public OcrAssistenteConsole(InterpretacaoPedidoServico? interpretador = null)
    {
        if (interpretador is not null)
            _interpretacao = new InterpretacaoOcrAssistenteServico(interpretador);
    }

    private bool _cabecalhoExibido;

    // Modo original: nunca encaminha um pedido ao fluxo comercial.
    public async Task ExecutarAsync()
    {
        while (await LerPedidoAsync() is not null) { }
    }

    // Retorna somente um novo pedido validado e autorizado.
    // Null representa saída/EOF, nunca um pedido parcial ou descartado.
    public async Task<InterpretacaoPedidoDto?> LerPedidoAsync(bool encaminharParaVenda = false)
    {
        if (!_cabecalhoExibido)
        {
            Console.WriteLine("=== ASSISTENTE SIMON - OCR LOCAL ===");
            Console.WriteLine("Utilize apenas imagens e dados fictícios.");
            Console.WriteLine("A imagem e o texto original nunca serão enviados ao Gemini.");
            Console.WriteLine("Digite SAIR para encerrar.");
            _cabecalhoExibido = true;
        }

        while (true)
        {
            Console.WriteLine();
            Console.Write("Caminho da imagem: ");
            var caminho = Console.ReadLine();

            if (caminho is null || caminho.Trim().Equals("SAIR", StringComparison.OrdinalIgnoreCase))
                return null;

            caminho = caminho.Trim().Trim('"');
            if (!File.Exists(caminho))
            {
                Console.WriteLine("Arquivo não encontrado.");
                continue;
            }

            try
            {
                await using var fluxo = File.OpenRead(caminho);
                var inicio = System.Diagnostics.Stopwatch.StartNew();
                var resultado = await _ocr.ExtrairTextoAsync(fluxo);
                inicio.Stop();

                Console.WriteLine();
                Console.WriteLine("=== IMAGEM VALIDADA ===");
                Console.WriteLine($"Formato: {resultado.Imagem.Formato}");
                Console.WriteLine($"Largura: {resultado.Imagem.Largura}");
                Console.WriteLine($"Altura: {resultado.Imagem.Altura}");
                Console.WriteLine($"Tempo: {inicio.Elapsed.TotalSeconds:F2}s");

                Console.WriteLine();
                Console.WriteLine("=== TEXTO ORIGINAL ===");
                Console.WriteLine(ExibirSeguro(resultado.Texto));

                var pedido = await RevisarTextoAsync(_limpeza.Limpar(resultado.Texto));
                if (pedido is null)
                    continue;

                if (encaminharParaVenda)
                {
                    Console.WriteLine("A próxima etapa consulta o catálogo e permite confirmar o cliente e a venda.");
                    Console.Write("Digite REVISAR para abrir o fluxo de vendas ou Enter para descartar: ");
                    if (Console.ReadLine()?.Trim() != "REVISAR")
                    {
                        Console.WriteLine("Pedido descartado. Nenhum cadastro ou venda foi gravado.");
                        continue;
                    }
                }

                return pedido;
            }
            catch (Exception)
            {
                Console.WriteLine("Não foi possível processar a imagem.");
            }
        }
    }

    private async Task<InterpretacaoPedidoDto?> RevisarTextoAsync(string texto)
    {
        while (true)
        {
            var resultado = _protecao.Proteger(texto);

            Console.WriteLine();
            Console.WriteLine("=== TEXTO LIMPO ===");
            Console.WriteLine(ExibirSeguro(texto));
            Console.WriteLine();
            Console.WriteLine("=== TEXTO PROTEGIDO ===");
            Console.WriteLine(ExibirSeguro(resultado.TextoProtegido));
            Console.WriteLine();
            Console.WriteLine("=== DADOS IDENTIFICADOS ===");

            if (resultado.DadosProtegidos.Count == 0)
                Console.WriteLine("Nenhum dado pessoal identificado automaticamente.");
            else
                foreach (var dado in resultado.DadosProtegidos)
                    Console.WriteLine($"{dado.Identificador} - {dado.Tipo}");

            Console.WriteLine();
            Console.WriteLine("Atenção: a proteção automática pode não identificar todos os dados pessoais.");
            Console.WriteLine();
            Console.WriteLine("=== REVISÃO LOCAL ===");
            Console.WriteLine("1 - Corrigir texto extraído");
            Console.WriteLine("2 - Concluir revisão local (sem Gemini)");
            if (_interpretacao is not null)
                Console.WriteLine("3 - Preparar prévia comercial para interpretar");
            Console.WriteLine("0 - Descartar");
            Console.Write("Escolha: ");

            switch (Console.ReadLine())
            {
                case "1":
                    var corrigido = LerTextoCorrigido();
                    if (!string.IsNullOrWhiteSpace(corrigido))
                        texto = _limpeza.Limpar(corrigido);
                    break;

                case "2":
                    if (string.IsNullOrWhiteSpace(texto))
                    {
                        Console.WriteLine("O texto está vazio.");
                        break;
                    }

                    Console.WriteLine();
                    Console.WriteLine("Revisão local concluída.");
                    Console.WriteLine("Envio externo: BLOQUEADO.");
                    Console.WriteLine("Nenhuma nova requisição ao Gemini nesta revisão.");
                    return null;

                case "3" when _interpretacao is not null:
                    var pedido = await InterpretarPreviaAsync(resultado);
                    if (pedido is not null)
                        return pedido;
                    break;

                case "0":
                case null:
                    Console.WriteLine("Processamento descartado.");
                    return null;

                default:
                    Console.WriteLine("Opção inválida.");
                    break;
            }
        }
    }

    private async Task<InterpretacaoPedidoDto?> InterpretarPreviaAsync(ResultadoProtecaoDadosAssistente protecao)
    {
        PreviaComercialOcrAssistente previa;
        try
        {
            previa = _preparacao.Preparar(protecao);
        }
        catch (InvalidDataException ex)
        {
            Console.WriteLine($"Envio bloqueado: {ex.Message}");
            return null;
        }

        Console.WriteLine();
        Console.WriteLine("=== ÚNICO TEXTO COMERCIAL A ENVIAR ===");
        Console.WriteLine(previa.MensagemComercial);
        Console.WriteLine("(A instrução fixa do assistente acompanha a mensagem.)");
        Console.WriteLine();
        Console.WriteLine("=== DADOS QUE PERMANECEM LOCAIS ===");
        Console.WriteLine($"Cliente: {ExibirSeguro(previa.ClienteLocal ?? "Não informado")}");
        Console.WriteLine($"Telefone: {ExibirSeguro(previa.TelefoneLocal ?? "Não informado")}");
        Console.WriteLine($"Endereço: {ExibirSeguro(previa.EnderecoLocal ?? "Não informado")}");
        Console.WriteLine($"Vazios prometidos: {previa.VaziosDeclarados?.ToString() ?? "Não informado"}");
        Console.WriteLine($"Empréstimo previsto: {previa.EmprestimoPrevisto?.ToString() ?? "Pendente"}");
        Console.WriteLine();
        Console.WriteLine("Confira o pedido inteiro, inclusive os dados locais.");
        Console.WriteLine("Somente dados fictícios. Isso pode consumir a cota do Gemini.");
        Console.WriteLine("Nenhuma venda, cadastro de cliente ou pagamento será registrado.");
        Console.Write("Digite INTERPRETAR para autorizar, ou Enter para voltar: ");

        if (Console.ReadLine()?.Trim() != "INTERPRETAR")
        {
            Console.WriteLine("Envio não autorizado. Nenhuma chamada foi feita nesta tentativa.");
            return null;
        }

        try
        {
            var pedido = await _interpretacao!.InterpretarAsync(previa, true);
            Console.WriteLine();
            Console.WriteLine("=== INTERPRETAÇÃO CONFERIDA (SOMENTE PRÉVIA) ===");
            Console.WriteLine($"Intenção: {pedido.Intencao}");
            Console.WriteLine($"Cliente: {ExibirSeguro(pedido.Cliente ?? "Não informado")}");
            Console.WriteLine($"Telefone: {ExibirSeguro(pedido.Telefone ?? "Não informado")}");
            Console.WriteLine($"Endereço: {ExibirSeguro(pedido.Endereco ?? "Não informado")}");
            Console.WriteLine($"Recebimento: {pedido.ModalidadeRecebimento ?? "Pendente"}");
            var item = pedido.Itens.Single();
            Console.WriteLine($"Produto: {item.Produto} | Quantidade: {item.Quantidade} | Modalidade: {item.TipoVenda ?? "Pendente"}");
            Console.WriteLine($"Pagamento: {pedido.FormaPagamento ?? "Pendente"} / {pedido.SituacaoPagamento}");
            Console.WriteLine($"Previsão: {pedido.PrevisaoPagamento ?? "Não informada"}");
            Console.WriteLine($"Vazios prometidos: {previa.VaziosDeclarados?.ToString() ?? "Pendente"}");
            Console.WriteLine($"Empréstimo previsto: {previa.EmprestimoPrevisto?.ToString() ?? "Pendente"}");
            foreach (var pendencia in pedido.InformacoesFaltantes)
                Console.WriteLine($"- {ExibirSeguro(pendencia)}");
            Console.WriteLine("Confirme cliente, catálogo, entrega, preços, recebimento e vazios no fluxo oficial de vendas.");
            Console.WriteLine("Nenhuma operação comercial foi gravada. Somente a cota do Gemini pode ter sido atualizada.");
            return pedido;
        }
        catch (Exception)
        {
            // Não imprimir conteúdo da resposta, corpo HTTP, dados da imagem ou segredo.
            Console.WriteLine("Não foi possível obter uma interpretação compatível com a prévia. Nenhuma operação comercial foi gravada.");
            Console.WriteLine("A tentativa pode ter consumido cota do Gemini.");
            return null;
        }
    }

    private static string ExibirSeguro(string texto) =>
        new string(texto.Where(c => !char.IsControl(c) || c == '\n' || c == '\r').ToArray());

    private static string? LerTextoCorrigido()
    {
        Console.WriteLine();
        Console.WriteLine("Digite ou cole o texto corrigido.");
        Console.WriteLine("Digite FIM em uma linha separada para concluir.");
        Console.WriteLine("Digite CANCELAR para voltar.");

        var texto = new StringBuilder();
        while (true)
        {
            var linha = Console.ReadLine();
            if (linha is null || linha.Equals("CANCELAR", StringComparison.OrdinalIgnoreCase))
                return null;
            if (linha.Equals("FIM", StringComparison.OrdinalIgnoreCase))
                return texto.ToString().Trim();
            if (texto.Length + linha.Length + 2 > 20000)
            {
                Console.WriteLine("Texto acima do limite permitido.");
                return null;
            }
            texto.AppendLine(linha);
        }
    }
}
