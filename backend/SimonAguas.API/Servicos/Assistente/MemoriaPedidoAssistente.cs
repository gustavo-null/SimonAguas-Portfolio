using System.Globalization;
using System.Text;
using SimonAguas.API.DTOs.Assistente;

namespace SimonAguas.API.Servicos.Assistente;

// Uma instância por rascunho, descartada antes da consulta e revisão comercial.
// Não pertence ao DI singleton, não escreve em banco/arquivo e não retém sessão.
public sealed class MemoriaPedidoAssistente : IDisposable
{
    public const int MaximoMensagens = 8;
    public const int MaximoCaracteres = 4000;
    public static readonly TimeSpan ValidadeInatividade = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan ValidadeTotal = TimeSpan.FromMinutes(30);

    private readonly InterpretacaoPedidoServico _interprete;
    private readonly TimeProvider _relogio;
    private readonly List<string> _mensagens = new();
    private readonly DateTimeOffset _inicio;
    private DateTimeOffset _ultimaAtividade;
    private InterpretacaoPedidoDto? _atual;

    public MemoriaPedidoAssistente(InterpretacaoPedidoServico interprete, string mensagem,
        InterpretacaoPedidoDto pedido, TimeProvider? relogio = null)
    {
        ArgumentNullException.ThrowIfNull(interprete);
        ArgumentNullException.ThrowIfNull(pedido);
        if (!HistoricoValido(new[] { mensagem }) || pedido.Intencao != "registrar_venda")
            throw new ArgumentException("A memória começa somente com um novo pedido de venda.");

        _interprete = interprete;
        _relogio = relogio ?? TimeProvider.System;
        _inicio = _ultimaAtividade = _relogio.GetUtcNow();
        _mensagens.Add(mensagem.Trim());
        _atual = pedido;
    }

    public bool Expirada =>
        _relogio.GetUtcNow() - _ultimaAtividade >= ValidadeInatividade ||
        _relogio.GetUtcNow() - _inicio >= ValidadeTotal;

    public bool Encerrada => _atual is null;
    public int QuantidadeMensagens => _mensagens.Count;
    public InterpretacaoPedidoDto? Atual => Expirada ? null : _atual;

    public static bool HistoricoValido(IReadOnlyList<string>? mensagens)
    {
        if (mensagens is null || mensagens.Count is < 1 or > MaximoMensagens)
            return false;
        return mensagens.All(m => !string.IsNullOrWhiteSpace(m)) &&
            mensagens.Sum(m => (long)m.Length) <= MaximoCaracteres;
    }

    public async Task<string?> ComplementarAsync(string mensagem, CancellationToken token = default)
    {
        if (Encerrada || Expirada)
        {
            Dispose();
            return "A conversa expirou ou foi encerrada. Envie um novo pedido completo.";
        }
        var historico = _mensagens.Append(mensagem).ToArray();
        if (!HistoricoValido(historico))
        {
            Dispose();
            return "Limite da conversa atingido. Envie novamente o pedido completo.";
        }

        InterpretacaoPedidoDto resposta;
        try
        {
            resposta = await _interprete.InterpretarConversaAsync(historico, token);
        }
        catch
        {
            // Nunca permitir confirmar uma versão anterior após perder uma correção.
            Dispose();
            throw;
        }

        if (Encerrada || Expirada)
        {
            Dispose();
            return "A conversa foi encerrada ou expirou durante a interpretação.";
        }
        if (resposta.Intencao != "registrar_venda")
        {
            Dispose();
            return resposta.Intencao == "cancelar_pedido"
                ? "Rascunho cancelado. Nenhuma venda foi registrada."
                : "A mensagem indica outra operação. Envie um novo pedido completo, sem misturar assuntos.";
        }
        if (MudouIdentificacao(_atual!, resposta))
        {
            Dispose();
            return "O nome ou telefone do cliente mudou ou desapareceu. Envie o pedido completo novamente.";
        }

        _mensagens.Add(mensagem.Trim());
        _atual = resposta;
        _ultimaAtividade = _relogio.GetUtcNow();
        return null;
    }

    // Uma conversa nunca seleciona automaticamente um cliente ou confirma dados.
    public InterpretacaoPedidoDto? Concluir()
    {
        if (Expirada)
        {
            Dispose();
            return null;
        }
        var pedido = _atual;
        if (pedido is null || pedido.PossuiAmbiguidade || (pedido.Alternativas?.Count ?? 0) > 0)
            return null;
        Dispose();
        return pedido;
    }

    private static bool MudouIdentificacao(InterpretacaoPedidoDto anterior, InterpretacaoPedidoDto atual)
    {
        var nome = NormalizarNome(anterior.Cliente);
        var telefone = NormalizarTelefone(anterior.Telefone);
        return (nome.Length > 0 && nome != NormalizarNome(atual.Cliente)) ||
            (telefone.Length > 0 && telefone != NormalizarTelefone(atual.Telefone));
    }

    private static string NormalizarNome(string? valor) =>
        string.Join(" ", new string((valor ?? "").Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .Select(char.ToLowerInvariant).ToArray())
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string NormalizarTelefone(string? valor)
    {
        var digitos = new string((valor ?? "").Where(char.IsDigit).ToArray());
        return (digitos.Length is 12 or 13) && digitos.StartsWith("55", StringComparison.Ordinal)
            ? digitos[2..] : digitos;
    }

    public void Dispose()
    {
        _mensagens.Clear();
        _atual = null;
    }
}
