using System.Text.RegularExpressions;

namespace SimonAguas.API.Dados;

// A lista é configuração do ambiente, nunca parte do código ou dos logs.
public sealed class UsuariosAutorizados
{
    private readonly HashSet<string> nomes;
    private readonly bool desenvolvimento;

    public UsuariosAutorizados(string? lista, bool desenvolvimento)
    {
        this.desenvolvimento = desenvolvimento;
        nomes = (lista ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => n.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        if (nomes.Any(n => !Regex.IsMatch(n, @"\A[a-z0-9_.@+\-]{1,256}\z") ||
            (!desenvolvimento && n == "simonaguas")))
            throw new InvalidOperationException("Lista de usuários autorizados inválida.");
    }

    public bool TemContas => nomes.Count > 0;

    public bool Permitido(string? nome) => nome is not null &&
        (nomes.Contains(nome.Trim().ToLowerInvariant()) ||
            (desenvolvimento && nome.Trim().Equals("simonaguas", StringComparison.OrdinalIgnoreCase)));
}
