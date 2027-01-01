using System.Text.Json;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Vendas;

namespace SimonAguas.API.Servicos.Assistente;

// Armazenamento temporário dos rascunhos do assistente.
public sealed class RascunhosHttpAssistenteServico(TimeProvider relogio)
{
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(30);

    private readonly object _bloqueio = new();
    private readonly Dictionary<Guid, Entrada> _entradas = new();
    private readonly HashSet<Guid> _ocupadas = new();

    public SessaoRascunhoHttp? GuardarInterpretacao(
        string usuario,
        InterpretacaoPedidoDto pedido,
        int? vaziosDeclarados,
        int? emprestimoPrevisto)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(usuario);
        ArgumentNullException.ThrowIfNull(pedido);

        if (pedido.Intencao != "registrar_venda" ||
            pedido.PossuiAmbiguidade ||
            (pedido.Alternativas?.Count ?? 0) != 0)
        {
            return null;
        }

        lock (_bloqueio)
        {
            LimparExpiradas();

            if (_entradas.Count >= 64 ||
                _entradas.Values.Count(e => e.Usuario == usuario) >= 4)
            {
                return null;
            }

            var sessao = new SessaoRascunhoHttp(
                Guid.NewGuid(),
                0,
                relogio.GetUtcNow().Add(Validade),
                pedido,
                vaziosDeclarados,
                emprestimoPrevisto);

            _entradas.Add(sessao.Id, new(usuario, Copiar(sessao)));

            return Copiar(sessao);
        }
    }

    public SessaoRascunhoHttp? Obter(string usuario, Guid id)
    {
        lock (_bloqueio)
        {
            LimparExpiradas();

            return _entradas.TryGetValue(id, out var entrada) &&
                   entrada.Usuario == usuario
                ? Copiar(entrada.Sessao)
                : null;
        }
    }

    public ResultadoAlteracaoRascunho Atualizar(
        string usuario,
        SessaoRascunhoHttp nova,
        out SessaoRascunhoHttp? atualizada)
    {
        lock (_bloqueio)
        {
            atualizada = null;

            LimparExpiradas();

            if (!_entradas.TryGetValue(nova.Id, out var entrada) ||
                entrada.Usuario != usuario)
            {
                return ResultadoAlteracaoRascunho.Ausente;
            }

            if (_ocupadas.Contains(nova.Id) ||
                entrada.Sessao.Versao != nova.Versao)
            {
                return ResultadoAlteracaoRascunho.Conflito;
            }

            // O pedido original, o dono e a validade não mudam.
            var anterior = entrada.Sessao;

            var proxima = anterior with
            {
                Versao = anterior.Versao + 1,
                Rascunho = nova.Rascunho,
                Busca = nova.Busca,
                Sugestoes = nova.Sugestoes,
                CadastroProposto = nova.CadastroProposto
            };

            _entradas[nova.Id] = new(usuario, Copiar(proxima));

            atualizada = Copiar(proxima);

            return ResultadoAlteracaoRascunho.Ok;
        }
    }

    public ResultadoAlteracaoRascunho Descartar(
        string usuario,
        Guid id,
        long versao)
    {
        lock (_bloqueio)
        {
            LimparExpiradas();

            if (!_entradas.TryGetValue(id, out var entrada) ||
                entrada.Usuario != usuario)
            {
                return ResultadoAlteracaoRascunho.Ausente;
            }

            if (_ocupadas.Contains(id) ||
                entrada.Sessao.Versao != versao)
            {
                return ResultadoAlteracaoRascunho.Conflito;
            }

            _entradas.Remove(id);

            return ResultadoAlteracaoRascunho.Ok;
        }
    }

    // Reserva exclusiva para cadastro definitivo de cliente.
    public ResultadoAlteracaoRascunho ReservarCadastro(
        string usuario,
        Guid id,
        long versao,
        out SessaoRascunhoHttp? sessao)
    {
        lock (_bloqueio)
        {
            sessao = null;

            LimparExpiradas();

            if (!_entradas.TryGetValue(id, out var entrada) ||
                entrada.Usuario != usuario)
            {
                return ResultadoAlteracaoRascunho.Ausente;
            }

            if (entrada.Sessao.Versao != versao ||
                !_ocupadas.Add(id))
            {
                return ResultadoAlteracaoRascunho.Conflito;
            }

            sessao = Copiar(entrada.Sessao);

            return ResultadoAlteracaoRascunho.Ok;
        }
    }

    public SessaoRascunhoHttp ConcluirCadastro(
        string usuario,
        SessaoRascunhoHttp nova)
    {
        lock (_bloqueio)
        {
            if (!_ocupadas.Contains(nova.Id) ||
                !_entradas.TryGetValue(nova.Id, out var entrada) ||
                entrada.Usuario != usuario ||
                entrada.Sessao.Versao != nova.Versao)
            {
                throw new InvalidOperationException(
                    "Reserva inválida.");
            }

            var proxima = entrada.Sessao with
            {
                Versao = nova.Versao + 1,
                Rascunho = nova.Rascunho,
                CadastroProposto = null,
                Busca = null
            };

            _entradas[nova.Id] = new(usuario, Copiar(proxima));

            return Copiar(proxima);
        }
    }

    public void LiberarCadastro(Guid id)
    {
        lock (_bloqueio)
        {
            _ocupadas.Remove(id);
        }
    }

    // Reserva exclusiva para registro definitivo da venda.
    // Compartilha o bloqueio utilizado pelo cadastro de clientes.
    public ResultadoAlteracaoRascunho ReservarVenda(
        string usuario,
        Guid id,
        long versao,
        out SessaoRascunhoHttp? sessao)
    {
        return ReservarCadastro(
            usuario,
            id,
            versao,
            out sessao);
    }

    // Chamado somente após o registro bem-sucedido da venda.
    public void ConcluirVenda(
        string usuario,
        Guid id,
        long versao)
    {
        lock (_bloqueio)
        {
            if (!_ocupadas.Contains(id) ||
                !_entradas.TryGetValue(id, out var entrada) ||
                entrada.Usuario != usuario ||
                entrada.Sessao.Versao != versao)
            {
                throw new InvalidOperationException(
                    "Reserva de venda inválida.");
            }

            // A venda já está persistida no banco.
            // O rascunho não poderá ser editado ou reutilizado.
            _entradas.Remove(id);
        }
    }

    public void LiberarVenda(Guid id)
    {
        lock (_bloqueio)
        {
            _ocupadas.Remove(id);
        }
    }

    internal void Limpar()
    {
        lock (_bloqueio)
        {
            LimparExpiradas();
        }
    }

    internal void LimparTudo()
    {
        lock (_bloqueio)
        {
            foreach (var id in _entradas.Keys
                         .Where(id => !_ocupadas.Contains(id))
                         .ToArray())
            {
                _entradas.Remove(id);
            }
        }
    }

    private void LimparExpiradas()
    {
        var agora = relogio.GetUtcNow();

        foreach (var id in _entradas
                     .Where(e =>
                         e.Value.Sessao.ExpiraEm <= agora &&
                         !_ocupadas.Contains(e.Key))
                     .Select(e => e.Key)
                     .ToArray())
        {
            _entradas.Remove(id);
        }
    }

    // Nenhum chamador recebe a referência mutável
    // armazenada no singleton.
    private static T? CopiarJson<T>(T? valor)
        where T : class
    {
        return valor is null
            ? null
            : JsonSerializer.Deserialize<T>(
                JsonSerializer.Serialize(valor));
    }

    private static SessaoRascunhoHttp Copiar(
        SessaoRascunhoHttp sessao)
    {
        return sessao with
        {
            Pedido = CopiarJson(sessao.Pedido)!,
            Rascunho = CopiarRascunho(sessao.Rascunho),
            Busca = CopiarJson(sessao.Busca),
            Sugestoes = CopiarJson(sessao.Sugestoes),
            CadastroProposto = CopiarJson(sessao.CadastroProposto)
        };
    }

    private static RascunhoVendaAssistenteDto? CopiarRascunho(
        RascunhoVendaAssistenteDto? rascunho)
    {
        if (rascunho is null)
        {
            return null;
        }

        var copia = new RascunhoVendaAssistenteDto
        {
            IntencaoValida = rascunho.IntencaoValida,
            Cliente = rascunho.Cliente,
            Entrega = rascunho.Entrega,
            RecebimentoConfirmado = rascunho.RecebimentoConfirmado,
            Endereco = rascunho.Endereco,
            Pagamento = rascunho.Pagamento,
            ValorRecebidoConfirmado = rascunho.ValorRecebidoConfirmado,
            Vencimento = rascunho.Vencimento,
            VaziosDevolvidos = rascunho.VaziosDevolvidos,

            VaziosPorProduto = rascunho.VaziosPorProduto?
                .Select(v => new VaziosProdutoDto
                {
                    ProdutoId = v.ProdutoId,
                    Quantidade = v.Quantidade
                })
                .ToList()
        };

        copia.Itens.AddRange(rascunho.Itens);

        return copia;
    }

    private sealed record Entrada(
        string Usuario,
        SessaoRascunhoHttp Sessao);
}

public enum ResultadoAlteracaoRascunho
{
    Ok,
    Ausente,
    Conflito
}

// Uso interno pelo servidor; não é DTO de entrada HTTP.
public sealed record SessaoRascunhoHttp(
    Guid Id,
    long Versao,
    DateTimeOffset ExpiraEm,
    InterpretacaoPedidoDto Pedido,
    int? VaziosDeclarados,
    int? EmprestimoPrevisto,
    RascunhoVendaAssistenteDto? Rascunho = null,
    ResultadoBuscaClienteDto? Busca = null,
    PreviaItensAssistenteDto? Sugestoes = null,
    RevisaoCadastroClienteAssistenteDto? CadastroProposto = null);