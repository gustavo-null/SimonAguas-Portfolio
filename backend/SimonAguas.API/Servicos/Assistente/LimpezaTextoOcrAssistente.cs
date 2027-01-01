using System.Text;
using System.Text.RegularExpressions;

namespace SimonAguas.API.Servicos.Assistente;

public sealed class LimpezaTextoOcrAssistente
{
    private static readonly TimeSpan TempoRegex =
        TimeSpan.FromMilliseconds(200);

    private static readonly Regex SeparadorData = new(
        @"^(Hoje|Ontem|Hoje às|Mensagens não lidas)$",
        RegexOptions.IgnoreCase,
        TempoRegex);

    // As letras O, Q, P, I e L podem aparecer no lugar de ícones.
    // Não permite outras palavras ao redor de "Mensagem".
    private const string GlifosInterface =
        @"[\s<>()\[\]{}0-9OoPpQqIl|✓✔,.:;!?/\x5c_+•·\-]";

    private static readonly Regex CampoMensagem = new(
        "^" + GlifosInterface + "{0,30}Mensagem" +
        GlifosInterface + "{0,30}$",
        RegexOptions.IgnoreCase,
        TempoRegex);

    private static readonly Regex HorarioIsolado = new(
        @"^\d{1,2}:\d{2}\s*[✓✔]*$",
        RegexOptions.None,
        TempoRegex);

    private static readonly Regex HorarioComMarcador = new(
        @"\s+\d{1,2}:\d{2}\s+[✓✔4]+\s*$",
        RegexOptions.None,
        TempoRegex);

    private static readonly Regex RuidoVisual = new(
        "^" + GlifosInterface + "{1,40}$",
        RegexOptions.IgnoreCase,
        TempoRegex);

    // Fragmento de figurinha observado em OCR. Só será removido se estiver
    // imediatamente antes de um horário isolado e do rodapé reconhecido.
    private static readonly Regex RuidoFigurinha = new(
        @"^e:\s*[Oo0]$",
        RegexOptions.IgnoreCase,
        TempoRegex);

    // Corrige somente as expressões conhecidas neste contexto de entrega.
    // Não é uma correção ortográfica geral e não muda quantidades.
    private static readonly Regex ReferenciaColada = new(
        @"\b(?:(?<inicio>na minha)(?<local>loja|casa)|(?<inicio>no meu)(?<local>trabalho))\b",
        RegexOptions.IgnoreCase,
        TempoRegex);

    // Alguns horários ao lado da última mensagem são lidos como ",..6".
    // Exige uma referência de entrega conhecida e evidência adicional de
    // horário + figurinha + rodapé. Não remove um único separador decimal
    // ou valores/horários digitados pelo cliente.
    private static readonly Regex HorarioCorrompidoAposReferencia = new(
        @"(?<referencia>\b(?:na minha loja|na minha casa|no meu trabalho))\s*[,.:…]{2,}\s*\d{1,2}$",
        RegexOptions.IgnoreCase,
        TempoRegex);

    private static readonly Regex Espacos = new(
        @"[ \t]+",
        RegexOptions.None,
        TempoRegex);

    public string Limpar(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);

        if (texto.Length > 20000)
        {
            throw new InvalidDataException(
                "Texto acima do limite permitido.");
        }

        if (string.IsNullOrWhiteSpace(texto))
            return string.Empty;

        var linhas = texto
            .Normalize(NormalizationForm.FormC)
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Split('\n');

        var resultado = new List<string>();

        foreach (var linhaOriginal in linhas)
        {
            var linha = Espacos.Replace(
                linhaOriginal.Trim(), " ");

            if (string.IsNullOrWhiteSpace(linha))
                continue;

            if (SeparadorData.IsMatch(linha))
                continue;

            // Preserva linhas numéricas e horários isolados no conteúdo.
            resultado.Add(linha);
        }

        // A remoção adicional exige o campo de mensagem próximo ao fim e
        // somente símbolos de interface depois dele.
        int indiceCampo = resultado.FindLastIndex(
            linha => CampoMensagem.IsMatch(linha));

        if (indiceCampo >= 0 &&
            indiceCampo >= resultado.Count - 5 &&
            resultado.Skip(indiceCampo + 1)
                .All(linha => RuidoVisual.IsMatch(linha)))
        {
            resultado.RemoveRange(
                indiceCampo,
                resultado.Count - indiceCampo);

            bool removeuHorario = false;
            bool removeuFigurinha = false;

            if (resultado.Count > 0 &&
                HorarioIsolado.IsMatch(resultado[^1]))
            {
                resultado.RemoveAt(resultado.Count - 1);
                removeuHorario = true;

                if (resultado.Count > 0 &&
                    RuidoFigurinha.IsMatch(resultado[^1]))
                {
                    resultado.RemoveAt(resultado.Count - 1);
                    removeuFigurinha = true;
                }
            }

            if (resultado.Count > 0)
            {
                int ultimo = resultado.Count - 1;

                if (!removeuHorario || removeuFigurinha)
                {
                    resultado[ultimo] = HorarioComMarcador.Replace(
                        resultado[ultimo], "");
                }

                // Corrige a separação de palavras somente na última linha
                // antes do rodapé, após identificar o contexto de entrega.
                if (resultado[ultimo].Contains("entregar", StringComparison.OrdinalIgnoreCase) ||
                    resultado[ultimo].Contains("entrega", StringComparison.OrdinalIgnoreCase) ||
                    resultado[ultimo].Contains("aqui em ", StringComparison.OrdinalIgnoreCase))
                {
                    resultado[ultimo] = ReferenciaColada.Replace(
                        resultado[ultimo], "${inicio} ${local}");
                }

                if (removeuHorario && removeuFigurinha)
                {
                    resultado[ultimo] =
                        HorarioCorrompidoAposReferencia.Replace(
                            resultado[ultimo], "${referencia}");
                }
            }
        }

        return string.Join(
            "\n",
            resultado.Where(
                linha => !string.IsNullOrWhiteSpace(linha)));
    }
}
