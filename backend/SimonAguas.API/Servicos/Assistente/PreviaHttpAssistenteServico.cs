namespace SimonAguas.API.Servicos.Assistente;

// Registro temporário, em memória, por usuário. A prévia não é um comando
// de venda, e não pode ser reconstruída pelo cliente a partir de JSON.
public sealed class PreviaHttpAssistenteServico : IDisposable
{
    private readonly TimeProvider _relogio;
    private readonly ITimer _limpeza;
    public RascunhosHttpAssistenteServico Rascunhos { get; }

    public PreviaHttpAssistenteServico(TimeProvider relogio)
    {
        _relogio = relogio;
        Rascunhos = new RascunhosHttpAssistenteServico(relogio);
        _limpeza = relogio.CreateTimer(_ => Limpar(), null,
            TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(5);
    private const int MaximoGlobal = 64;
    private const int MaximoPorUsuario = 4;
    private readonly object _bloqueio = new();
    private readonly Dictionary<Guid, Entrada> _entradas = new();

    public (Guid Id, DateTimeOffset ExpiraEm)? Criar(string usuarioId, PreviaComercialOcrAssistente previa)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(usuarioId);
        ArgumentNullException.ThrowIfNull(previa);
        lock (_bloqueio)
        {
            var agora = _relogio.GetUtcNow();
            RemoverExpiradas(agora);
            if (_entradas.Count >= MaximoGlobal ||
                _entradas.Values.Count(e => e.UsuarioId == usuarioId) >= MaximoPorUsuario)
                return null;

            var id = Guid.NewGuid();
            var expiraEm = agora.Add(Validade);
            _entradas.Add(id, new Entrada(usuarioId, previa, null, expiraEm));
            return (id, expiraEm);
        }
    }

    // Consumir atomicamente antes de consultar a IA. Nenhuma tentativa
    // concorrente pode usar o mesmo id, nem mesmo após falha externa.
    public PreviaComercialOcrAssistente? Consumir(string usuarioId, Guid id)
    {
        lock (_bloqueio)
        {
            RemoverExpiradas(_relogio.GetUtcNow());
            if (!_entradas.TryGetValue(id, out var entrada) || entrada.UsuarioId != usuarioId || entrada.Previa is null)
                return null;
            _entradas.Remove(id);
            return entrada.Previa;
        }
    }

    public (Guid Id, DateTimeOffset ExpiraEm)? CriarContextual(
        string usuarioId, PreviaContextualAssistente previa)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(usuarioId);
        ArgumentNullException.ThrowIfNull(previa);
        lock (_bloqueio)
        {
            var agora = _relogio.GetUtcNow();
            RemoverExpiradas(agora);
            if (_entradas.Count >= MaximoGlobal ||
                _entradas.Values.Count(e => e.UsuarioId == usuarioId) >= MaximoPorUsuario)
                return null;
            var id = Guid.NewGuid();
            var expira = agora.Add(Validade);
            _entradas.Add(id, new Entrada(usuarioId, null, previa, expira));
            return (id, expira);
        }
    }

    public PreviaContextualAssistente? ConsumirContextual(string usuarioId, Guid id)
    {
        lock (_bloqueio)
        {
            RemoverExpiradas(_relogio.GetUtcNow());
            if (!_entradas.TryGetValue(id, out var entrada) ||
                entrada.UsuarioId != usuarioId || entrada.Contextual is null)
                return null;
            _entradas.Remove(id);
            return entrada.Contextual;
        }
    }

    public bool Descartar(string usuarioId, Guid id)
    {
        lock (_bloqueio)
        {
            RemoverExpiradas(_relogio.GetUtcNow());
            return _entradas.TryGetValue(id, out var entrada) &&
                entrada.UsuarioId == usuarioId && _entradas.Remove(id);
        }
    }

    private void Limpar()
    {
        lock (_bloqueio)
            RemoverExpiradas(_relogio.GetUtcNow());
        Rascunhos.Limpar();
    }

    public void Dispose()
    {
        _limpeza.Dispose();
        lock (_bloqueio)
            _entradas.Clear();
        Rascunhos.LimparTudo();
    }

    private void RemoverExpiradas(DateTimeOffset agora)
    {
        foreach (Guid id in _entradas.Where(p => p.Value.ExpiraEm <= agora)
            .Select(p => p.Key).ToArray())
            _entradas.Remove(id);
    }

    private sealed record Entrada(string UsuarioId, PreviaComercialOcrAssistente? Previa,
        PreviaContextualAssistente? Contextual, DateTimeOffset ExpiraEm);
}
