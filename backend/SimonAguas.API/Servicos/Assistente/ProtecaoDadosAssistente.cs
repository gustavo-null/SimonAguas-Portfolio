using System.Text;
using System.Text.RegularExpressions;

namespace SimonAguas.API.Servicos.Assistente;

public sealed record DadoProtegidoAssistente(
    string Identificador,
    string Tipo,
    string ValorOriginal);

public sealed class ResultadoProtecaoDadosAssistente
{
    public string TextoProtegido { get; init; } = "";

    public IReadOnlyList<DadoProtegidoAssistente> DadosProtegidos
        { get; init; } = [];

    public bool RequerRevisao => true;

    public bool EnvioAutorizado => false;
}

public sealed class ProtecaoDadosAssistente
{
    private static readonly TimeSpan TempoRegex =
        TimeSpan.FromMilliseconds(200);

    // Referências informais de entrega: apenas localização delimitada e
    // complemento conhecido. Não captura texto livre após uma instrução.
    // A referência não é um endereço completo nem uma entrega confirmada.
    private const string PalavraLocalidade =
        @"(?!(?:e|ou|não|nao|sem|vou|quero|queria|manda|mande|pago|paguei|pagar|pagamento|pix|dinheiro|fiado|troca|recarga|devolver|vazios|completo|completos|ignore|registre|registrar|venda|cobrar|cancele|cancelar|confirme|confirmar|gratuito|grátis|gratis|na|no|em|rua|avenida|av|travessa|alameda|estrada|rodovia|logradouro)\b)[\p{L}]{1,40}";

    private const string ReferenciaEntrega =
        PalavraLocalidade + @"(?:[ \t]+" + PalavraLocalidade + @"){0,4}" +
        @"[ \t]+(?:na minha loja|na minha casa|no meu trabalho)" +
        @"(?=[ \t]*(?:[,.!?;]|\r?\n|$))";

    // Nome declarado no contexto comercial, sem engolir as instruções seguintes.
    private const string PalavraNome =
        @"(?!(?:e|ou|vai|vou|quer|queria|quero|paga|pagou|pagar|pix|dinheiro|fiado|troca|entrega|retirada|devolveu|comprou|pediu|pede|não|nao|como|tem|está|esta|deve|novo|novos|fictício|ficticio|pelo|pela|por|no|na|para|com|sem|já|ja|cadastrado|cadastro|existente|encontrado|selecionado|certo|correto|acima|abaixo|ignore|registre|registrar|confirme|confirmar|cancelar|cancele)\b)[\p{L}]{1,40}";
    private const string NomeDeclarado =
        PalavraNome + @"(?:[ \t]+" + PalavraNome + @"){0,4}" +
        @"(?=[ \t]+(?:e|ou|vai|vou|quer|queria|paga|pagou|pagar|pix|dinheiro|fiado|troca|entrega|retirada|devolveu|comprou|pediu|pede|não|nao|tem|deve)\b|[,.!?;\r\n]|$)";

    // Campos administrativos explicitamente rotulados; a pontuação e os
    // conectivos delimitam o dado, mantendo a instrução comercial visível.
    private const string DelimitadoresNomeAdmin =
        @"com|mora|e|ou|para|depois|telefone|endereço|endereco|celular|referência|referencia|agora|que|mudou|cadastre|altere|reajuste|quer|queria|quero|pagou|paga|pagar|pediu|comprou|devolveu|encomendou|quitou|entrega|retirada|pix|fiado|dinheiro|troca|vai|vou|ignore|registre|registrar|confirme|confirmar|cancele|cancelar";
    private const string RaizNomeAdmin =
        @"(?!(?:chamad[oa]|novo|nova|nome|" + DelimitadoresNomeAdmin + @")\b)[\p{L}][\p{L}'’-]{0,39}" +
        @"(?:[ \t]+(?!(?:" + DelimitadoresNomeAdmin + @")\b)[\p{L}][\p{L}'’-]{0,39}){0,4}";
    // Sufixo curto para distinguir homônimos, sem absorver números longos ou valores decimais.
    private const string SufixoNomeAdmin = @"[ \t]+[0-9]{1,4}(?![0-9]|[.,][0-9])";
    private const string FimNomeAdmin =
        @"(?=[ \t]*(?:[,.;!?\r\n]|$)|[ \t]+(?:" + DelimitadoresNomeAdmin + @")\b)";
    private const string NomeAdmin = RaizNomeAdmin + "(?:" + SufixoNomeAdmin + ")?" + FimNomeAdmin;

    private const string CampoAdmin =
        @"[^\r\n.!?;\[]+?(?=[ \t]*(?:[;.!?\r\n\[]|$)|[ \t]*,[ \t]*(?:telefone|celular|whatsapp|referência|referencia|endereço|endereco|nome)\b|[ \t]+(?:e|depois)[ \t]+(?:cadastre|registre|altere|atualize|edite|aumente|reduza|reajuste|mude|consulte)\b)";

    private static readonly (string Tipo, Regex Padrao)[] Regras =
    [
        ("EMAIL", CriarRegex(
            @"[\w.%+\-]+@[\w.\-]+\.[a-z]{2,}")),

        ("CHAVE_PIX", CriarRegex(
            @"\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b")),

        ("DOCUMENTO", CriarRegex(
            @"(?<!\d)\d{2}\.?\d{3}\.?\d{3}/?\d{4}-?\d{2}(?!\d)")),

        ("DOCUMENTO", CriarRegex(
            @"(?<!\d)\d{3}\.\d{3}\.\d{3}-\d{2}(?!\d)")),

        // Identificadores com rótulo explícito (inclusive OCR com pontuação).
        ("DOCUMENTO", CriarRegex(
            @"(?<=\bcpf: )[0-9]{11}(?!\d)")),

        ("DOCUMENTO", CriarRegex(
            @"(?<=\bcpf )[0-9]{11}(?!\d)")),

        ("ENDERECO", CriarRegex(
            @"(?<=\bcep: )\d{5}-?\d{3}(?!\d)")),

        ("ENDERECO", CriarRegex(
            @"(?<=\bcep )\d{5}-?\d{3}(?!\d)")),

        ("TELEFONE", CriarRegex(
            @"(?<!\d)(?:\+55\s*)?(?:\(\d{2}\)|\d{2})[\s\-]*9?\d{4}[\s\-]*\d{4}(?!\d)")),

        ("ENDERECO", CriarRegex(
            @"(?<=\bentregar aqui em )" + ReferenciaEntrega)),

        ("ENDERECO", CriarRegex(
            @"(?<=\bentregar em )" + ReferenciaEntrega)),

        ("ENDERECO", CriarRegex(@"(?<=\bendereço: )" + CampoAdmin)),
        ("ENDERECO", CriarRegex(@"(?<=\bendereco: )" + CampoAdmin)),
        ("ENDERECO", CriarRegex(@"(?<=\bmora em )" + CampoAdmin)),
        ("REFERENCIA", CriarRegex(@"(?<=\breferência: )" + CampoAdmin)),
        ("REFERENCIA", CriarRegex(@"(?<=\breferencia: )" + CampoAdmin)),
        ("REFERENCIA", CriarRegex(@"(?<=\bponto de referência: )" + CampoAdmin)),

        ("ENDERECO", CriarRegex(
            @"\b(?:rua|avenida|travessa|alameda|estrada|rodovia|logradouro|av\.)\s+" + CampoAdmin)),

        ("REFERENCIA", CriarRegex(
            @"\b(?:perto d[aeo]|próximo [aà]|ao lado d[aeo]|em frente [aà]|atrás d[aeo])\s+[^\r\n.!?;]+")),

        // A declaração com sufixo numérico deve vir antes dos nomes conhecidos:
        // um nome cadastrado mais curto pode ser prefixo de um cadastro novo.
        ("CLIENTE", CriarRegex(
            @"(?:(?<=\bchamada )|(?<=\bchamado )|(?<=\bnome novo: )|(?<=\bnovo nome: )|(?<=\bnome para )|(?<=\bcadastre cliente )|(?<=\bcadastrar cliente )|(?<=\batualize cliente )|(?<=\bedite cliente )|(?<=\bnome:)|(?<=\bcliente:)|(?<=\bmeu nome [ée])\b|(?<=\bme chamo)\b|(?<=\baqui [ée])\b)[ \t]*(?:\r?\n[ \t]*)?" +
            RaizNomeAdmin + SufixoNomeAdmin + FimNomeAdmin)),

        ("CLIENTE", new Regex(
            @"(?<![^\r\n])\p{Lu}[\p{L}]{1,39}(?:[ \t]+(?:de|da|do|dos|das|\p{Lu}[\p{L}]{1,39})){1,5}(?=[ \t]+(?i:pagou|devolveu|comprou|pediu|quer|encomendou|quitou)\b)",
            RegexOptions.CultureInvariant, TempoRegex)),

        ("CLIENTE", CriarRegex(
            @"(?<=\baqui é )[\p{L}]+(?:[ \t]+[\p{L}]+){0,3}(?=[,.!?\r\n]|$)")),

        ("CLIENTE", CriarRegex(@"(?<=\bchamada )" + NomeAdmin)),
        ("CLIENTE", CriarRegex(@"(?<=\bchamado )" + NomeAdmin)),
        ("CLIENTE", CriarRegex(@"(?<=\bnome novo: )" + NomeAdmin)),
        ("CLIENTE", CriarRegex(@"(?<=\bnovo nome: )" + NomeAdmin)),
        ("CLIENTE", CriarRegex(@"(?<=\bnome para )" + NomeAdmin)),
        ("CLIENTE", CriarRegex(@"(?<=\bcadastre cliente )" + NomeAdmin)),
        ("CLIENTE", CriarRegex(@"(?<=\bcadastrar cliente )" + NomeAdmin)),
        ("CLIENTE", CriarRegex(@"(?<=\batualize cliente )" + NomeAdmin)),
        ("CLIENTE", CriarRegex(@"(?<=\bedite cliente )" + NomeAdmin)),
        ("CLIENTE", CriarRegex(@"(?<=\bnome:)[ \t]*" + NomeAdmin)),
        ("CLIENTE", CriarRegex(@"(?<=\bcliente:)[ \t]*" + NomeAdmin)),

        ("CLIENTE", CriarRegex(@"(?<=\bcliente )" + NomeDeclarado)),
        ("CLIENTE", CriarRegex(@"(?<=\bcliente: )" + NomeDeclarado)),

        ("CLIENTE", CriarRegex(
            @"(?:(?<=\bmeu nome [ée])|(?<=\bme chamo))\b[ \t]*(?:\r?\n[ \t]*)?" + NomeAdmin))
    ];

    private static Regex CriarRegex(string padrao)
    {
        return new Regex(
            padrao,
            RegexOptions.IgnoreCase |
            RegexOptions.CultureInvariant,
            TempoRegex);
    }

    private static string PadraoNomeConhecido(string nome)
    {
        // O cadastro pode conter acentos que o texto digitado/OCR omitiu.
        var padrao = new StringBuilder();
        foreach (char c in nome.Normalize(NormalizationForm.FormC))
            padrao.Append(char.ToLowerInvariant(c) switch
            {
                'a' or 'á' or 'à' or 'â' or 'ã' or 'ä' => "[aáàâãä]",
                'e' or 'é' or 'ê' or 'è' or 'ë' => "[eéêèë]",
                'i' or 'í' or 'ì' or 'î' or 'ï' => "[iíìîï]",
                'o' or 'ó' or 'ô' or 'õ' or 'ò' or 'ö' => "[oóôõòö]",
                'u' or 'ú' or 'ù' or 'û' or 'ü' => "[uúùûü]",
                'c' or 'ç' => "[cç]",
                _ => Regex.Escape(c.ToString())
            });
        return padrao.ToString();
    }

    public ResultadoProtecaoDadosAssistente Proteger(
        string texto, IReadOnlyList<string>? nomesConhecidos = null)
    {
        ArgumentNullException.ThrowIfNull(texto);

        if (texto.Length > 20000)
        {
            throw new InvalidDataException(
                "Texto acima do limite permitido.");
        }

        var dados = new List<DadoProtegidoAssistente>();

        var contadores = new Dictionary<string, int>();

        string protegido = texto;

        // Nomes completos do cadastro: correspondência por palavra, sem
        // adivinhar apelidos, sem IDs e sem enviar nomes que não aparecem.
        var regras = Regras.ToList();
        if (nomesConhecidos is not null)
        {
            var nomes = nomesConhecidos
                .Where(n => !string.IsNullOrWhiteSpace(n) && n.Length <= 100)
                .Select(n => n.Trim())
                .Where(n => n.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 2)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(n => n.Length).ToArray();
            // Lotes limitam o tamanho da expressão e preservam precedência.
            // A declaração com sufixo numérico tem prioridade; os nomes
            // conhecidos ainda precedem os outros padrões de conversa.
            var indice = regras.FindIndex(r => r.Tipo == "CLIENTE" &&
                (r.Padrao.Options & RegexOptions.IgnoreCase) == 0);
            foreach (var lote in nomes.Chunk(100))
            {
                var alternativas = string.Join("|", lote.Select(n =>
                    string.Join(@"[ \t]+", n.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(PadraoNomeConhecido))));
                regras.Insert(indice++, ("CLIENTE", CriarRegex(
                    @"(?<![\p{L}\p{N}_])(?:" + alternativas + @")(?![\p{L}\p{N}_])")));
            }
        }

        foreach (var regra in regras)
        {
            var quantidadeAnterior = dados.Count;
            protegido = regra.Padrao.Replace(
                protegido,
                correspondencia =>
                {
                    var valorOriginal = regra.Tipo == "CLIENTE"
                        ? correspondencia.Value.Trim() : correspondencia.Value;
                    var espacoInicial = regra.Tipo == "CLIENTE"
                        ? correspondencia.Value[..(correspondencia.Value.Length - correspondencia.Value.TrimStart().Length)]
                        : "";
                    var existente = dados.FirstOrDefault(
                        dado =>
                            dado.Tipo == regra.Tipo &&
                            string.Equals(
                                dado.ValorOriginal,
                                valorOriginal,
                                StringComparison.OrdinalIgnoreCase));

                    if (existente is not null)
                        return espacoInicial + existente.Identificador;

                    contadores.TryGetValue(
                        regra.Tipo, out int numero);

                    string identificador;

                    do
                    {
                        numero++;

                        identificador =
                            $"[{regra.Tipo}_{numero:D2}]";
                    }
                    while (texto.Contains(
                        identificador,
                        StringComparison.OrdinalIgnoreCase));

                    contadores[regra.Tipo] = numero;

                    dados.Add(
                        new DadoProtegidoAssistente(
                            identificador,
                            regra.Tipo,
                            valorOriginal));

                    return espacoInicial + identificador;
                });

            // Uma apresentação pode repetir o nome no cabeçalho de um print.
            // Reutiliza somente o nome completo com sufixo já identificado,
            // sem mascarar palavras isoladas nem inventar outro cadastro.
            foreach (var nome in dados.Skip(quantidadeAnterior).Where(d =>
                d.Tipo == "CLIENTE" && Regex.IsMatch(d.ValorOriginal, @"[ \t][0-9]{1,4}$",
                    RegexOptions.CultureInvariant, TempoRegex)))
            {
                var partes = nome.ValorOriginal.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                var padrao = @"(?<![\p{L}\p{N}_])" +
                    string.Join(@"[ \t]+", partes.Select(Regex.Escape)) + @"(?![\p{L}\p{N}_])";
                protegido = CriarRegex(padrao).Replace(protegido, _ => nome.Identificador);
            }
        }

        // Cabeçalho em linha própria também pode repetir um nome sem sufixo.
        foreach (var nome in dados.Where(d => d.Tipo == "CLIENTE"))
        {
            var partes = nome.ValorOriginal.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length < 2) continue;
            var padrao = @"(?m)^[ \t]*" + string.Join(@"[ \t]+", partes.Select(Regex.Escape)) + @"(?=[ \t]*\r?$)";
            protegido = CriarRegex(padrao).Replace(protegido, _ => nome.Identificador);
        }

        return new ResultadoProtecaoDadosAssistente
        {
            TextoProtegido = protegido,
            DadosProtegidos = dados.AsReadOnly()
        };
    }
}
