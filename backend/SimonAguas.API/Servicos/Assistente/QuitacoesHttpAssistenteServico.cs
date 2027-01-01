using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

// Cópia imutável dos fatos verificados no servidor.
// Não contém telefone, endereço, credenciais ou texto recebido pelo Gemini.
public sealed record DadosQuitacaoHttpAssistente(
    int ClienteId,
    string NomeCliente,
    int ContaId,
    Guid ContaIdSincronizacao,
    int VendaId,
    decimal SaldoPendente,
    FormaPagamento FormaPagamento);

public sealed record RevisaoQuitacaoHttpAssistente(
    Guid Id,
    long Versao,
    DateTimeOffset ExpiraEm,
    DadosQuitacaoHttpAssistente Dados);

public enum ResultadoConsumoQuitacao
{
    Ok,
    Ausente,
    Conflito
}

// Uma revisão é imutável. Alterar dados exige uma nova revisão com novo ID.
// O ID também será a chave de sincronização da operação oficial.
// O armazenamento é apenas temporário: a recuperação de pagamentos
// definitivos deverá consultar o banco, não esta classe.
public sealed class QuitacoesHttpAssistenteServico : IDisposable
{
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(5);
    public const int MaximoPorUsuario = 4;
    public const int MaximoGlobal = 64;

    private readonly TimeProvider _relogio;
    private readonly ITimer _limpeza;
    private readonly object _bloqueio = new();
    private readonly Dictionary<Guid, Entrada> _entradas = new();
    private bool _descartado;

    public QuitacoesHttpAssistenteServico(TimeProvider relogio)
    {
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
        _limpeza = relogio.CreateTimer(
            _ => Limpar(),
            null,
            TimeSpan.FromMinutes(1),
            TimeSpan.FromMinutes(1));
    }

    public RevisaoQuitacaoHttpAssistente? Criar(
        string usuarioId,
        DadosQuitacaoHttpAssistente dados)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(usuarioId);
        ArgumentNullException.ThrowIfNull(dados);

        if (dados.ClienteId <= 0 ||
            string.IsNullOrWhiteSpace(dados.NomeCliente) ||
            dados.ContaId <= 0 ||
            dados.ContaIdSincronizacao == Guid.Empty ||
            dados.VendaId <= 0 ||
            dados.SaldoPendente <= 0 ||
            dados.SaldoPendente > 9999999999.99m ||
            decimal.Round(dados.SaldoPendente, 2) != dados.SaldoPendente ||
            !Enum.IsDefined(dados.FormaPagamento))
        {
            throw new ArgumentException(
                "Dados da revisão de quitação inválidos.", nameof(dados));
        }

        lock (_bloqueio)
        {
            VerificarDisponibilidade();
            var agora = _relogio.GetUtcNow();
            RemoverExpiradas(agora);

            // Uma nova revisão desta conta invalida a revisão anterior
            // do mesmo operador. Nunca reaproveita a sua chave.
            foreach (var idAnterior in _entradas
                .Where(p => p.Value.UsuarioId == usuarioId &&
                    p.Value.Revisao.Dados.ContaId == dados.ContaId)
                .Select(p => p.Key).ToArray())
            {
                _entradas.Remove(idAnterior);
            }

            if (_entradas.Count >= MaximoGlobal ||
                _entradas.Values.Count(e => e.UsuarioId == usuarioId) >= MaximoPorUsuario)
                return null;

            var revisao = new RevisaoQuitacaoHttpAssistente(
                Guid.NewGuid(), 1, agora.Add(Validade), dados);

            _entradas.Add(revisao.Id, new Entrada(usuarioId, revisao));
            return revisao;
        }
    }

    public RevisaoQuitacaoHttpAssistente? Obter(string usuarioId, Guid id)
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
    // Após resultado incerto, consultar a chave persistente, não recriar o pagamento.
    public ResultadoConsumoQuitacao Consumir(
        string usuarioId,
        Guid id,
        long versao,
        out RevisaoQuitacaoHttpAssistente? revisao)
    {
        lock (_bloqueio)
        {
            VerificarDisponibilidade();
            RemoverExpiradas(_relogio.GetUtcNow());
            revisao = null;

            if (!_entradas.TryGetValue(id, out var entrada) ||
                entrada.UsuarioId != usuarioId)
                return ResultadoConsumoQuitacao.Ausente;

            if (entrada.Revisao.Versao != versao)
                return ResultadoConsumoQuitacao.Conflito;

            _entradas.Remove(id);
            revisao = entrada.Revisao;
            return ResultadoConsumoQuitacao.Ok;
        }
    }

    public ResultadoConsumoQuitacao Descartar(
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
            throw new ObjectDisposedException(nameof(QuitacoesHttpAssistenteServico));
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
        RevisaoQuitacaoHttpAssistente Revisao);
}
