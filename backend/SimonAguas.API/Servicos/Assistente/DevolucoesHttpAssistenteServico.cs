namespace SimonAguas.API.Servicos.Assistente;

// Cópia imutável dos fatos verificados no servidor.
// Não contém telefone, endereço, credenciais ou texto recebido pelo Gemini.
public sealed record DadosDevolucaoHttpAssistente(
    int ClienteId,
    string NomeCliente,
    int EmprestimoId,
    Guid EmprestimoIdSincronizacao,
    int ProdutoId,
    string NomeProduto,
    int SaldoPendente,
    int Quantidade);

public sealed record RevisaoDevolucaoHttpAssistente(
    Guid Id,
    long Versao,
    DateTimeOffset ExpiraEm,
    DadosDevolucaoHttpAssistente Dados);

public enum ResultadoConsumoDevolucao
{
    Ok,
    Ausente,
    Conflito
}

// Uma revisão é imutável. Alterar dados exige uma nova revisão com novo ID.
// O ID também será a chave de sincronização da operação oficial.
// O armazenamento é apenas temporário: a recuperação de devoluções
// definitivas deverá consultar o banco, não esta classe.
public sealed class DevolucoesHttpAssistenteServico : IDisposable
{
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(5);
    public const int MaximoPorUsuario = 4;
    public const int MaximoGlobal = 64;

    private readonly TimeProvider _relogio;
    private readonly ITimer _limpeza;
    private readonly object _bloqueio = new();
    private readonly Dictionary<Guid, Entrada> _entradas = new();
    private bool _descartado;

    public DevolucoesHttpAssistenteServico(TimeProvider relogio)
    {
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
        _limpeza = relogio.CreateTimer(
            _ => Limpar(),
            null,
            TimeSpan.FromMinutes(1),
            TimeSpan.FromMinutes(1));
    }

    public RevisaoDevolucaoHttpAssistente? Criar(
        string usuarioId,
        DadosDevolucaoHttpAssistente dados)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(usuarioId);
        ArgumentNullException.ThrowIfNull(dados);

        if (dados.ClienteId <= 0 ||
            string.IsNullOrWhiteSpace(dados.NomeCliente) ||
            dados.EmprestimoId <= 0 ||
            dados.EmprestimoIdSincronizacao == Guid.Empty ||
            dados.ProdutoId <= 0 ||
            string.IsNullOrWhiteSpace(dados.NomeProduto) ||
            dados.SaldoPendente <= 0 ||
            dados.Quantidade <= 0 ||
            dados.Quantidade > dados.SaldoPendente)
        {
            throw new ArgumentException(
                "Dados da revisão de devolução inválidos.", nameof(dados));
        }

        lock (_bloqueio)
        {
            VerificarDisponibilidade();
            var agora = _relogio.GetUtcNow();
            RemoverExpiradas(agora);

            // Uma nova revisão deste empréstimo invalida a revisão anterior
            // do mesmo operador. Nunca reaproveita a sua chave.
            foreach (var idAnterior in _entradas
                .Where(p => p.Value.UsuarioId == usuarioId &&
                    p.Value.Revisao.Dados.EmprestimoId == dados.EmprestimoId)
                .Select(p => p.Key).ToArray())
            {
                _entradas.Remove(idAnterior);
            }

            if (_entradas.Count >= MaximoGlobal ||
                _entradas.Values.Count(e => e.UsuarioId == usuarioId) >= MaximoPorUsuario)
                return null;

            var revisao = new RevisaoDevolucaoHttpAssistente(
                Guid.NewGuid(), 1, agora.Add(Validade), dados);

            _entradas.Add(revisao.Id, new Entrada(usuarioId, revisao));
            return revisao;
        }
    }

    public RevisaoDevolucaoHttpAssistente? Obter(string usuarioId, Guid id)
    {
        lock (_bloqueio)
        {
            VerificarDisponibilidade();
            RemoverExpiradas(_relogio.GetUtcNow());

            return _entradas.TryGetValue(id, out var entrada) &&
                entrada.UsuarioId == usuarioId
                ? entrada.Revisao
                : null;
        }
    }

    // Consumir atomicamente ANTES de iniciar a gravação oficial.
    // Uma chamada concorrente nunca obtém a mesma revisão.
    // Após resultado incerto, consultar a chave persistente, não recriar a devolução.
    public ResultadoConsumoDevolucao Consumir(
        string usuarioId,
        Guid id,
        long versao,
        out RevisaoDevolucaoHttpAssistente? revisao)
    {
        lock (_bloqueio)
        {
            VerificarDisponibilidade();
            RemoverExpiradas(_relogio.GetUtcNow());
            revisao = null;

            if (!_entradas.TryGetValue(id, out var entrada) ||
                entrada.UsuarioId != usuarioId)
                return ResultadoConsumoDevolucao.Ausente;

            if (entrada.Revisao.Versao != versao)
                return ResultadoConsumoDevolucao.Conflito;

            _entradas.Remove(id);
            revisao = entrada.Revisao;
            return ResultadoConsumoDevolucao.Ok;
        }
    }

    public ResultadoConsumoDevolucao Descartar(
        string usuarioId,
        Guid id,
        long versao) => Consumir(usuarioId, id, versao, out _);

    private void Limpar()
    {
        lock (_bloqueio)
        {
            if (!_descartado)
                RemoverExpiradas(_relogio.GetUtcNow());
        }
    }

    private void RemoverExpiradas(DateTimeOffset agora)
    {
        foreach (var id in _entradas
            .Where(e => e.Value.Revisao.ExpiraEm <= agora)
            .Select(e => e.Key).ToArray())
            _entradas.Remove(id);
    }

    private void VerificarDisponibilidade()
    {
        if (_descartado)
            throw new ObjectDisposedException(nameof(DevolucoesHttpAssistenteServico));
    }

    public void Dispose()
    {
        lock (_bloqueio)
        {
            if (_descartado)
                return;

            _descartado = true;
            _entradas.Clear();
        }
        _limpeza.Dispose();
    }

    private sealed record Entrada(
        string UsuarioId,
        RevisaoDevolucaoHttpAssistente Revisao);
}
