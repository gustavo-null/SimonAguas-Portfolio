using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.ContasReceber;
using SimonAguas.API.DTOs.Emprestimos;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

// As tabelas comerciais só são alteradas pelos serviços oficiais.
internal sealed class OperacoesPendentesAssistenteServico(
    SimonAguasContexto banco, ContaReceberServico contas, EmprestimoServico emprestimos,
    IHttpContextAccessor acesso, SignInManager<IdentityUser> login,
    UserManager<IdentityUser> usuarios, IWebHostEnvironment ambiente,
    UsuariosAutorizados autorizados,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null)
{
    internal async Task<bool> ClienteValidoAsync(ClienteConfirmadoDto cliente)
    {
        var atual = await banco.Clientes.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == cliente.Id && c.Ativo);
        return atual is not null && atual.Nome == cliente.Nome;
    }

    internal Task<List<ContaReceberDto>> ContasAsync(int clienteId) => contas.ListarAsync(clienteId);
    internal Task<List<EmprestimoDto>> EmprestimosAsync(int clienteId) => emprestimos.ListarAsync(clienteId);

    private async Task<string?> VerificarSessaoAsync()
    {
        var principal = acesso.HttpContext?.User;
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente) || principal?.Identity?.IsAuthenticated != true ||
            !autorizados.Permitido(principal.Identity.Name) ||
            principal.HasClaim(UsuarioInicial.Troca, "1"))
            return "Sessão autenticada obrigatória.";
        var usuario = await login.ValidateSecurityStampAsync(principal);
        if (usuario is null || await usuarios.IsLockedOutAsync(usuario) ||
            (await usuarios.GetClaimsAsync(usuario)).Any(c =>
                c.Type == UsuarioInicial.Troca && c.Value == "1"))
            return "Sessão expirada ou conta bloqueada.";
        return null;
    }

    internal async Task<(Pagamento? Pagamento, string? Erro, bool JaExistia)> PagarAsync(
        InterpretacaoPedidoDto pedido, ClienteConfirmadoDto cliente, ContaReceberDto selecionada,
        decimal valor, FormaPagamento forma, Guid id)
    {
        var erro = await VerificarSessaoAsync();
        if (erro is not null) return (null, erro, false);
        if (id == Guid.Empty || !await ClienteValidoAsync(cliente))
            return (null, "Cliente ou identificador inválido.", false);
        erro = RegrasOperacoesPendentesAssistente.ConferirPagamento(pedido, cliente, selecionada, valor, forma);
        if (erro is not null) return (null, erro, false);
        var conta = await contas.BuscarPorIdAsync(selecionada.Id);
        if (conta is null || conta.VendaId != selecionada.VendaId ||
            conta.SaldoPendente != selecionada.SaldoPendente)
            return (null, "A conta mudou. Consulte novamente antes de confirmar.", false);
        erro = RegrasOperacoesPendentesAssistente.ConferirPagamento(pedido, cliente, conta, valor, forma);
        if (erro is not null) return (null, erro, false);
        // A transação oficial bloqueia a venda e recalcula o saldo antes de gravar.
        return await contas.RegistrarPagamentoAsync(conta.VendaId, new RegistrarPagamentoDto
        {
            IdSincronizacao = id, FormaPagamento = forma, Valor = valor
        });
    }

    internal async Task<ResultadoEmprestimo> DevolverAsync(InterpretacaoPedidoDto pedido,
        ClienteConfirmadoDto cliente, EmprestimoDto selecionado, int quantidade, Guid id)
    {
        var erro = await VerificarSessaoAsync();
        if (erro is not null) return new(403, Erro: erro);
        if (id == Guid.Empty || !await ClienteValidoAsync(cliente))
            return new(400, Erro: "Cliente ou identificador inválido.");
        erro = RegrasOperacoesPendentesAssistente.ConferirDevolucao(pedido, cliente, selecionado, quantidade);
        if (erro is not null) return new(400, Erro: erro);
        var atual = (await emprestimos.ListarAsync(cliente.Id, id: selecionado.Id)).SingleOrDefault();
        if (atual is null || atual.Saldo != selecionado.Saldo || atual.ProdutoId != selecionado.ProdutoId)
            return new(409, Erro: "Empréstimo alterado. Consulte novamente antes de confirmar.");
        erro = RegrasOperacoesPendentesAssistente.ConferirDevolucao(pedido, cliente, atual, quantidade);
        if (erro is not null) return new(400, Erro: erro);
        // O serviço oficial confere a marca, saldo esperado e concorrência.
        return await emprestimos.DevolverAsync(atual.Id,
            new DevolverDto(id, atual.ProdutoId, quantidade), atual.Saldo);
    }
}
