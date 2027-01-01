using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SimonAguas.API.Servicos.Assistente;

public sealed class ControladorConsumoGemini : IDisposable
{
    private readonly ConfiguracaoGemini _configuracao;
    private readonly TimeProvider _relogio;
    private readonly object _bloqueio = new();
    private readonly Queue<DateTimeOffset> _requisicoesRecentes = new();
    private readonly SemaphoreSlim _controleSimultaneo;
    private readonly TimeZoneInfo _fusoCota;
    private readonly ArmazenamentoConsumoGemini? _armazenamento;
    private DateOnly _diaAtual;
    private int _requisicoesHoje;

    public ControladorConsumoGemini(IOptions<ConfiguracaoGemini> configuracao,
        TimeProvider? relogio = null, IServiceScopeFactory? escopos = null)
    {
        _configuracao = configuracao.Value;
        _relogio = relogio ?? TimeProvider.System;
        if (_configuracao.LimiteRequisicoesPorMinuto <= 0 ||
            _configuracao.LimiteRequisicoesPorDia <= 0 ||
            _configuracao.MaximoRequisicoesSimultaneas <= 0)
            throw new InvalidOperationException("Os limites de consumo do Gemini são inválidos.");

        _fusoCota = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");
        _diaAtual = ObterDiaAtual(_relogio.GetUtcNow());
        _controleSimultaneo = new SemaphoreSlim(_configuracao.MaximoRequisicoesSimultaneas,
            _configuracao.MaximoRequisicoesSimultaneas);

        // A injeção de dependências fornece a fábrica de escopos automaticamente.
        // O modo em memória permanece apenas para construção manual, nos testes antigos.
        if (escopos is not null)
            _armazenamento = new ArmazenamentoConsumoGemini(
                escopos, _configuracao, _relogio, _fusoCota);
    }

    public async Task<IDisposable> AdquirirPermissaoAsync(CancellationToken cancellationToken = default)
    {
        await _controleSimultaneo.WaitAsync(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_armazenamento is not null)
            {
                await _armazenamento.ReservarAsync(cancellationToken);
            }
            else
            {
                lock (_bloqueio)
                {
                    var agora = _relogio.GetUtcNow();
                    AtualizarContadores(agora);
                    if (_requisicoesHoje >= _configuracao.LimiteRequisicoesPorDia)
                        throw new InvalidOperationException("O limite diário do Assistente Simon foi atingido.");
                    if (_requisicoesRecentes.Count >= _configuracao.LimiteRequisicoesPorMinuto)
                        throw new InvalidOperationException("O assistente recebeu muitas solicitações. Aguarde alguns instantes e tente novamente.");
                    _requisicoesRecentes.Enqueue(agora);
                    _requisicoesHoje++;
                }
            }
            return new Permissao(_controleSimultaneo);
        }
        catch
        {
            _controleSimultaneo.Release();
            throw;
        }
    }

    public (int RequisicoesHoje, int RequisicoesRestantesHoje,
        int RequisicoesUltimoMinuto, int RequisicoesRestantesMinuto) ConsultarConsumo()
    {
        if (_armazenamento is not null)
            return _armazenamento.Consultar();

        lock (_bloqueio)
        {
            AtualizarContadores(_relogio.GetUtcNow());
            return (_requisicoesHoje,
                Math.Max(0, _configuracao.LimiteRequisicoesPorDia - _requisicoesHoje),
                _requisicoesRecentes.Count,
                Math.Max(0, _configuracao.LimiteRequisicoesPorMinuto - _requisicoesRecentes.Count));
        }
    }

    private void AtualizarContadores(DateTimeOffset agora)
    {
        var dia = ObterDiaAtual(agora);
        if (dia > _diaAtual)
        {
            _diaAtual = dia;
            _requisicoesHoje = 0;
        }
        while (_requisicoesRecentes.Count > 0 &&
               agora - _requisicoesRecentes.Peek() >= TimeSpan.FromMinutes(1))
            _requisicoesRecentes.Dequeue();
    }

    private DateOnly ObterDiaAtual(DateTimeOffset agora) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agora, _fusoCota).DateTime);

    public void Dispose() => _controleSimultaneo.Dispose();

    private sealed class Permissao : IDisposable
    {
        private SemaphoreSlim? _semaforo;
        public Permissao(SemaphoreSlim semaforo) => _semaforo = semaforo;
        public void Dispose() => Interlocked.Exchange(ref _semaforo, null)?.Release();
    }
}
