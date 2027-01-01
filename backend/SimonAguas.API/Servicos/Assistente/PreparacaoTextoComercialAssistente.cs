using System.Text.RegularExpressions;

namespace SimonAguas.API.Servicos.Assistente;

public sealed class PreparacaoTextoComercialAssistente
{
    private static readonly HashSet<string> PalavrasPermitidas =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "manda", "mande", "mandar", "quero",
            "preciso", "comprar", "pedido",
            "água", "águas", "agua", "aguas",
            "demoágua", "demoagua",
            "testeágua", "testeagua",
            "troca", "recarga", "completo",
            "completos", "garrafão", "garrafões",
            "garrafao", "garrafoes",
            "vazio", "vazios",
            "devolver", "devolução",
            "emprestado", "emprestados",
            "devendo", "devo", "devendo",
            "um", "uma", "dois", "duas",
            "três", "tres", "quatro", "cinco",
            "seis", "sete", "oito", "nove", "dez",
            "entrega", "entregar", "retirada",
            "retirar", "buscar", "endereço",
            "cadastrado", "habitual",
            "pix", "dinheiro", "fiado",
            "pagar", "pago", "pagamento",
            "amanhã", "amanha", "hoje",
            "vou", "vai", "será",
            "corrige", "corrigir", "aliás",
            "apenas", "só", "mais", "menos",
            "vez", "outro", "outra",
            "fico", "fica", "ficar",
            "de", "da", "do", "das", "dos",
            "no", "na", "em", "para",
            "pra", "mim", "eu", "me",
            "o", "a", "os", "as", "e",
            "é", "com", "sem", "por",
            "ah", "viu", "sim", "não"
        };

    private static readonly Regex Tokens = new(
        @"\[[A-Z_]+_\d{2,4}\]|\p{L}+|\d+|[^\s]",
        RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(200));

    public string Preparar(
        ResultadoProtecaoDadosAssistente protecao,
        string textoRevisado)
    {
        ArgumentNullException.ThrowIfNull(protecao);
        ArgumentNullException.ThrowIfNull(textoRevisado);

        if (string.IsNullOrWhiteSpace(textoRevisado) ||
            textoRevisado.Length > 4000)
        {
            throw new InvalidDataException(
                "Texto comercial vazio ou acima do limite.");
        }

        var identificadores = protecao.DadosProtegidos
            .Where(d => d.Tipo is "CLIENTE" or "ENDERECO")
            .Select(d => d.Identificador)
            .ToHashSet(StringComparer.Ordinal);

        foreach (Match token in Tokens.Matches(textoRevisado))
        {
            var valor = token.Value;

            if (PalavrasPermitidas.Contains(valor))
                continue;

            if (identificadores.Contains(valor))
                continue;

            if (valor is "." or "," or "?" or "!")
                continue;

            if (int.TryParse(valor, out int quantidade) &&
                quantidade >= 1 &&
                quantidade <= 100 &&
                valor.Length <= 3)
            {
                continue;
            }

            throw new InvalidDataException(
                "Conteúdo fora do vocabulário comercial permitido.");
        }

        return textoRevisado.Trim();
    }
}
