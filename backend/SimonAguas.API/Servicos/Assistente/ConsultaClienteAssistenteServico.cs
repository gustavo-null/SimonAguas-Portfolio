using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;

namespace SimonAguas.API.Servicos.Assistente;

// Busca determinística e somente leitura. Nenhum cadastro é enviado ao Gemini.
// A decisão de vincular o cliente permanece com o funcionário.
public sealed class ConsultaClienteAssistenteServico(SimonAguasContexto banco)
{
    private const int MaximoCandidatos = 5;

    public Task<ResultadoBuscaClienteDto> BuscarAsync(
        InterpretacaoPedidoDto interpretacao,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(interpretacao);
        return BuscarAsync(interpretacao.Cliente, interpretacao.Telefone, cancellationToken);
    }

    public async Task<ResultadoBuscaClienteDto> BuscarAsync(
        string? nome, string? telefone, CancellationToken cancellationToken = default, int? ignorarClienteId = null)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (nome?.Length > 100 || telefone?.Length > 40)
            return Resultado("dados_invalidos", "Confira o nome e o telefone informados.");

        var nomeNormalizado = NormalizarNome(nome);
        var temTelefone = !string.IsNullOrWhiteSpace(telefone);
        var telefoneNormalizado = NormalizarTelefone(telefone);

        if (temTelefone && telefoneNormalizado is null)
            return Resultado("dados_invalidos", "Informe um telefone completo com DDD.");
        if (nomeNormalizado.Length < 2 && telefoneNormalizado is null)
            return Resultado("sem_identificacao", "Informe o nome ou telefone completo do cliente.");

        // Projeção mínima sem endereços e sem dados de vendas.
        // Para a pequena base atual, a normalização em memória evita diferenças
        // de acentuação e formatação entre MySQL, InMemory e cadastros antigos.
        var clientes = await banco.Clientes.AsNoTracking()
            .Where(c => ignorarClienteId == null || c.Id != ignorarClienteId)
            .Select(c => new Cadastro(c.Id, c.Nome, c.Telefone, c.Ativo))
            .ToListAsync(cancellationToken);

        var avaliados = clientes.Select(c =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new Avaliacao(c,
                AvaliarNome(nomeNormalizado, NormalizarNome(c.Nome)),
                telefoneNormalizado is not null &&
                    telefoneNormalizado == NormalizarTelefone(c.Telefone));
        }).ToList();

        var porTelefone = avaliados.Where(a => a.TelefoneIgual).ToList();
        var porNome = avaliados.Where(a => a.NivelNome >= 2).ToList();
        if (porNome.Count == 0)
            porNome = avaliados.Where(a => a.NivelNome == 1).ToList();

        if (telefoneNormalizado is not null)
        {
            if (porTelefone.Count > 1)
                return Resultado("ambiguo",
                    "Mais de um cadastro possui esse telefone. Confira a identidade do cliente.",
                    porTelefone.Concat(porNome));

            if (porTelefone.Count == 1)
            {
                var candidato = porTelefone[0];
                if (nomeNormalizado.Length >= 2 &&
                    (candidato.NivelNome < 2 ||
                     (candidato.NivelNome < 3 && porNome.Any(a =>
                         a.Cadastro.Id != candidato.Cadastro.Id && a.NivelNome == 3))))
                    return Resultado("conflito",
                        "O nome e o telefone não correspondem com segurança ao mesmo cadastro.",
                        porTelefone.Concat(porNome));

                return ResultadoUnico(candidato);
            }

            if (porNome.Count > 0)
                return Resultado("conflito",
                    "Há nomes semelhantes, mas o telefone informado não consta nesses cadastros. Confira antes de criar ou alterar um cliente.",
                    porNome);

            return Resultado("nao_encontrado",
                "Nenhum cadastro correspondente foi encontrado. Confira os dados antes de cadastrar.");
        }

        if (porNome.Count == 0)
            return Resultado("nao_encontrado",
                "Nenhum cadastro correspondente foi encontrado. Confira os dados antes de cadastrar.");
        if (porNome.Count > 1)
            return Resultado("ambiguo",
                "Encontrei mais de um cadastro possível. Confirme qual é o cliente.", porNome);
        return ResultadoUnico(porNome[0]);
    }

    // O resultado da busca deve ser obtido no servidor, não de um JSON enviado
    // pelo cliente. Revalida o cadastro depois da decisão explícita do funcionário.
    public async Task<ResultadoConfirmacaoClienteDto> ConfirmarAsync(
        ResultadoBuscaClienteDto busca, int clienteId, bool incluirEndereco,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(busca);
        cancellationToken.ThrowIfCancellationRequested();

        if (busca.Situacao is not ("candidato_unico" or "ambiguo"))
            return new("selecao_invalida",
                "A identificação precisa ser esclarecida antes de confirmar o cliente.", null);

        var candidato = busca.Candidatos.FirstOrDefault(c => c.Id == clienteId && c.Ativo);
        if (clienteId <= 0 || candidato is null)
            return new("selecao_invalida",
                "Escolha um cliente ativo entre os candidatos exibidos.", null);

        var atual = await banco.Clientes.AsNoTracking()
            .Where(c => c.Id == clienteId && c.Ativo)
            .Select(c => new
            {
                c.Id,
                c.Nome,
                c.Telefone,
                Endereco = incluirEndereco ? c.Endereco : null,
                PontoReferencia = incluirEndereco ? c.PontoReferencia : null
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (atual is null || atual.Nome != candidato.Nome ||
            MascararTelefone(atual.Telefone) != candidato.TelefoneMascarado)
            return new("cadastro_alterado",
                "O cadastro mudou ou não está mais ativo. Faça uma nova busca.", null);

        return new("confirmado",
            "Cliente escolhido para a prévia. Nenhuma operação comercial foi registrada.",
            new ClienteConfirmadoDto(atual.Id, atual.Nome, atual.Endereco, atual.PontoReferencia));
    }

    private static ResultadoBuscaClienteDto ResultadoUnico(Avaliacao candidato)
    {
        if (!candidato.Cadastro.Ativo)
            return Resultado("cliente_inativo",
                "Encontrei um cadastro desativado. Revise o cadastro antes de registrar uma operação.",
                new[] { candidato });

        return Resultado("candidato_unico",
            "Encontrei um cadastro possível. Confirme se é o cliente correto.",
            new[] { candidato });
    }

    private static ResultadoBuscaClienteDto Resultado(
        string situacao, string mensagem, IEnumerable<Avaliacao>? avaliados = null)
    {
        var candidatos = (avaliados ?? Enumerable.Empty<Avaliacao>())
            .DistinctBy(a => a.Cadastro.Id)
            .OrderByDescending(a => a.TelefoneIgual)
            .ThenByDescending(a => a.NivelNome)
            .ThenBy(a => a.Cadastro.Nome, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.Cadastro.Id)
            .ToList();

        return new ResultadoBuscaClienteDto(situacao, mensagem,
            candidatos.Take(MaximoCandidatos).Select(a => new CandidatoClienteDto(
                a.Cadastro.Id, a.Cadastro.Nome, MascararTelefone(a.Cadastro.Telefone),
                a.Cadastro.Ativo, a.TelefoneIgual ? "telefone_exato" : a.NivelNome switch
                {
                    3 => "nome_exato",
                    2 => "nome_parcial",
                    _ => "nome_semelhante"
                })).ToList(), candidatos.Count);
    }

    internal static string NormalizarNome(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return string.Empty;

        var resultado = new StringBuilder();
        foreach (var caractere in valor.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(caractere) == UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsLetterOrDigit(caractere))
                resultado.Append(char.ToLowerInvariant(caractere));
            else if (resultado.Length > 0 && resultado[resultado.Length - 1] != ' ')
                resultado.Append(' ');
        }
        return resultado.ToString().Trim();
    }

    internal static string? NormalizarTelefone(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return null;
        valor = valor.Trim();
        if (valor.Any(c => !char.IsAsciiDigit(c) && !char.IsWhiteSpace(c) &&
                c is not ('+' or '(' or ')' or '-' or '.')) ||
            valor.Count(c => c == '+') > 1 ||
            (valor.Contains('+') && !valor.StartsWith('+')))
            return null;

        var digitos = new string(valor.Where(char.IsAsciiDigit).ToArray());
        var temPais = valor.StartsWith('+') || digitos.Length is 12 or 13;
        if (temPais)
        {
            if (!digitos.StartsWith("55") || digitos.Length is not (12 or 13))
                return null;
            digitos = digitos[2..];
        }
        // Não tenta completar DDD, inserir nono dígito ou comparar só sufixos.
        if (digitos.Length is not (10 or 11) || digitos[0] == '0' || digitos[1] == '0')
            return null;
        return digitos;
    }

    private static string? MascararTelefone(string? valor)
    {
        var normalizado = NormalizarTelefone(valor);
        return normalizado is null ? null : "•••• " + normalizado[^4..];
    }

    // Níveis de correspondência, não probabilidades de identidade.
    private static int AvaliarNome(string consulta, string cadastrado)
    {
        if (consulta.Length < 2 || cadastrado.Length == 0)
            return 0;
        if (consulta == cadastrado)
            return 3;

        var termos = consulta.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tokens = cadastrado.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // Nome incompleto, palavras em ordem diferente ou última palavra abreviada.
        // Cada termo deve corresponder a um token distinto do cadastro.
        var usados = new HashSet<int>();
        var parcial = true;
        for (var i = 0; i < termos.Length; i++)
        {
            var termo = termos[i];
            // Busca por índice para também suportar tokens repetidos.
            var indice = -1;
            for (var j = 0; j < tokens.Length; j++)
            {
                if (!usados.Contains(j) && tokens[j] == termo)
                {
                    indice = j;
                    break;
                }
            }
            if (indice < 0 && i == termos.Length - 1 && termo.Length >= 3)
            {
                for (var j = 0; j < tokens.Length; j++)
                {
                    if (!usados.Contains(j) && tokens[j].StartsWith(termo, StringComparison.Ordinal))
                    {
                        indice = j;
                        break;
                    }
                }
            }
            if (indice < 0)
            {
                parcial = false;
                break;
            }
            usados.Add(indice);
        }
        if (parcial)
            return 2;

        if (consulta.Length < 5)
            return 0;
        var limite = consulta.Length >= 10 ? 2 : 1;
        if (DistanciaEdicao(consulta, cadastrado, limite) <= limite)
            return 1;
        if (termos.Length == 1 && tokens.Any(t =>
                DistanciaEdicao(consulta, t, limite) <= limite))
            return 1;
        return 0;
    }

    private static int DistanciaEdicao(string a, string b, int limite)
    {
        if (Math.Abs(a.Length - b.Length) > limite)
            return limite + 1;
        var matriz = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) matriz[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) matriz[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
        for (var j = 1; j <= b.Length; j++)
        {
            matriz[i, j] = Math.Min(
                Math.Min(matriz[i - 1, j] + 1, matriz[i, j - 1] + 1),
                matriz[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                matriz[i, j] = Math.Min(matriz[i, j], matriz[i - 2, j - 2] + 1);
        }
        return matriz[a.Length, b.Length];
    }

    private sealed record Cadastro(int Id, string Nome, string? Telefone, bool Ativo);
    private sealed record Avaliacao(Cadastro Cadastro, int NivelNome, bool TelefoneIgual);
}
