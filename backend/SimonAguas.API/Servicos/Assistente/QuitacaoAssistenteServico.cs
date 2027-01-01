using Microsoft.Extensions.Options;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.ContasReceber;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

// Projeções específicas da quitação. Não incluem telefone ou endereço.
public sealed record ContaQuitacaoAssistenteDto(
    int Id,
    int VendaId,
    DateTime DataVenda,
    DateTime? DataVencimento,
    string TipoPendencia,
    decimal ValorTotal,
    decimal ValorRecebido,
    decimal SaldoPendente,
    bool Vencida);

public sealed record ResultadoContasQuitacaoAssistente(
    ClienteConfirmadoDto? Cliente,
    IReadOnlyList<ContaQuitacaoAssistenteDto> Contas,
    string? Erro);

public sealed record ResultadoPreparacaoQuitacaoAssistente(
    DadosQuitacaoHttpAssistente? Dados,
    string? Erro);

public sealed record PagamentoQuitacaoAssistenteDto(
    int Id,
    Guid IdSincronizacao,
    int VendaId,
    decimal Valor,
    string FormaPagamento,
    DateTime DataPagamento,
    string? RegistradoPor);

public sealed record ResultadoRegistroQuitacaoAssistente(
    PagamentoQuitacaoAssistenteDto? Pagamento,
    string? Erro,
    bool JaExistia);

public interface IQuitacaoAssistenteServico
{
    Task<bool> SessaoValidaAsync(string usuarioId, CancellationToken token);

    Task<ResultadoBuscaClienteDto> BuscarClienteAsync(
        string? nome, string? telefone, CancellationToken token);

    Task<ResultadoContasQuitacaoAssistente> ConsultarContasAsync(
        ConsultarContasQuitacaoHttpDto dto, CancellationToken token);

    Task<ResultadoPreparacaoQuitacaoAssistente> PrepararAsync(
        PrepararQuitacaoHttpDto dto, CancellationToken token);

    Task<ResultadoRegistroQuitacaoAssistente> RegistrarAsync(
        RevisaoQuitacaoHttpAssistente revisao, CancellationToken token);

    Task<PagamentoQuitacaoAssistenteDto?> RecuperarAsync(
        string usuarioId, Guid id, CancellationToken token);
}

// A escrita continua exclusivamente no serviço oficial de contas a receber,
// por meio do fluxo de operações pendentes já utilizado no console.
internal sealed class QuitacaoAssistenteServico(
    SimonAguasContexto banco,
    ConsultaClienteAssistenteServico clientes,
    OperacoesPendentesAssistenteServico operacoes,
    ContaReceberServico contas,
    IHttpContextAccessor acesso,
    SignInManager<IdentityUser> login,
    UserManager<IdentityUser> usuarios,
    IWebHostEnvironment ambiente,
    UsuariosAutorizados autorizados,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null) : IQuitacaoAssistenteServico
{
    public async Task<bool> SessaoValidaAsync(
        string usuarioId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var principal = acesso.HttpContext?.User;
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente) ||
            principal?.Identity?.IsAuthenticated != true ||
            string.IsNullOrWhiteSpace(usuarioId) ||
            principal.FindFirstValue(ClaimTypes.NameIdentifier) != usuarioId ||
            !autorizados.Permitido(principal.Identity.Name) ||
            principal.HasClaim(UsuarioInicial.Troca, "1"))
            return false;

        var usuario = await login.ValidateSecurityStampAsync(principal);
        if (usuario is null ||
            usuario.Id != usuarioId ||
            await usuarios.IsLockedOutAsync(usuario) ||
            (await usuarios.GetClaimsAsync(usuario)).Any(c =>
                c.Type == UsuarioInicial.Troca && c.Value == "1"))
            return false;

        token.ThrowIfCancellationRequested();
        return true;
    }

    public Task<ResultadoBuscaClienteDto> BuscarClienteAsync(
        string? nome, string? telefone, CancellationToken token) =>
        clientes.BuscarAsync(nome, telefone, token);

    public async Task<ResultadoContasQuitacaoAssistente> ConsultarContasAsync(
        ConsultarContasQuitacaoHttpDto dto, CancellationToken token)
    {
        var cliente = await ConfirmarClienteAsync(
            dto.Nome, dto.Telefone, dto.ClienteId, dto.ClienteConfirmado, token);
        if (cliente is null)
            return new(null, [], "Confirme um cliente ativo da busca atual.");

        var abertas = await operacoes.ContasAsync(cliente.Id);
        token.ThrowIfCancellationRequested();

        return new(cliente, abertas.Select(c => new ContaQuitacaoAssistenteDto(
            c.Id, c.VendaId, c.DataVenda, c.DataVencimento, c.TipoPendencia,
            c.ValorTotal, c.ValorRecebido, c.SaldoPendente, c.Vencida)).ToList(), null);
    }

    public async Task<ResultadoPreparacaoQuitacaoAssistente> PrepararAsync(
        PrepararQuitacaoHttpDto dto, CancellationToken token)
    {
        if (!dto.Recebido || !dto.FormaPagamento.HasValue)
            return new(null, "Declare o recebimento real e a forma de pagamento.");

        var cliente = await ConfirmarClienteAsync(
            dto.Nome, dto.Telefone, dto.ClienteId, dto.ClienteConfirmado, token);
        if (cliente is null)
            return new(null, "Confirme um cliente ativo da busca atual.");

        // A conta, a titularidade e o saldo vêm do banco, não de uma
        // interpretação ou dos valores calculados pelo navegador.
        var conta = await contas.BuscarPorIdAsync(dto.ContaId);
        token.ThrowIfCancellationRequested();

        if (conta is null || conta.IdSincronizacao == Guid.Empty)
            return new(null, "Conta a receber não localizada ou inválida.");

        var pedido = CriarDeclaracaoOperador(dto.ValorRecebido, dto.FormaPagamento.Value);
        var erro = RegrasOperacoesPendentesAssistente.ConferirPagamento(
            pedido, cliente, conta, dto.ValorRecebido, dto.FormaPagamento.Value);

        if (erro is not null)
            return new(null, erro);

        return new(new DadosQuitacaoHttpAssistente(
            cliente.Id, cliente.Nome, conta.Id, conta.IdSincronizacao,
            conta.VendaId, conta.SaldoPendente, dto.FormaPagamento.Value), null);
    }

    public async Task<ResultadoRegistroQuitacaoAssistente> RegistrarAsync(
        RevisaoQuitacaoHttpAssistente revisao, CancellationToken token)
    {
        var dados = revisao.Dados;
        // Reconstrói exclusivamente os valores da revisão do servidor.
        // Confere também a identidade persistente da conta antes da escrita.
        var conta = await contas.BuscarPorIdAsync(dados.ContaId);
        token.ThrowIfCancellationRequested();

        if (conta is null ||
            conta.IdSincronizacao != dados.ContaIdSincronizacao ||
            conta.VendaId != dados.VendaId ||
            conta.ClienteId != dados.ClienteId ||
            conta.NomeCliente != dados.NomeCliente ||
            conta.SaldoPendente != dados.SaldoPendente)
            return new(null, "A conta mudou. Consulte a dívida novamente antes de confirmar.", false);

        var cliente = new ClienteConfirmadoDto(dados.ClienteId, dados.NomeCliente, null, null);
        var pedido = CriarDeclaracaoOperador(dados.SaldoPendente, dados.FormaPagamento);
        var erro = RegrasOperacoesPendentesAssistente.ConferirPagamento(
            pedido, cliente, conta, dados.SaldoPendente, dados.FormaPagamento);

        if (erro is not null)
            return new(null, erro, false);

        // O serviço existente revalida a sessão, o cliente, a conta e o saldo.
        // A transação oficial decide sob bloqueio se o pagamento pode ser gravado.
        var resultado = await operacoes.PagarAsync(
            pedido, cliente, conta, dados.SaldoPendente, dados.FormaPagamento, revisao.Id);

        return new(resultado.Pagamento is null ? null : Converter(resultado.Pagamento),
            resultado.Erro, resultado.JaExistia);
    }

    public async Task<PagamentoQuitacaoAssistenteDto?> RecuperarAsync(
        string usuarioId, Guid id, CancellationToken token)
    {
        // Defesa adicional no serviço, mesmo se chamado fora do controller.
        if (id == Guid.Empty || !await SessaoValidaAsync(usuarioId, token))
            return null;

        // Apenas o responsável autenticado pode recuperar a confirmação.
        // A consulta não escreve e independe das revisões em memória.
        var pagamento = await banco.Pagamentos.AsNoTracking()
            .SingleOrDefaultAsync(p =>
                p.IdSincronizacao == id && p.ResponsavelId == usuarioId, token);

        return pagamento is null ? null : Converter(pagamento);
    }

    private async Task<ClienteConfirmadoDto?> ConfirmarClienteAsync(
        string? nome, string? telefone, int clienteId, bool confirmado,
        CancellationToken token)
    {
        if (!confirmado || clienteId <= 0)
            return null;

        var busca = await clientes.BuscarAsync(nome, telefone, token);
        var escolha = await clientes.ConfirmarAsync(
            busca, clienteId, incluirEndereco: false, cancellationToken: token);

        return escolha.Cliente;
    }

    private static InterpretacaoPedidoDto CriarDeclaracaoOperador(
        decimal valor, FormaPagamento forma) => new()
    {
        Intencao = "informar_pagamento",
        SituacaoPagamento = "declarado_realizado",
        ValorPagamentoInformado = valor,
        FormaPagamento = forma == FormaPagamento.Pix ? "pix" : "dinheiro"
    };

    private static PagamentoQuitacaoAssistenteDto Converter(Pagamento pagamento) =>
        new(pagamento.Id, pagamento.IdSincronizacao, pagamento.VendaId,
            pagamento.Valor, pagamento.FormaPagamento.ToString(),
            DateTime.SpecifyKind(pagamento.DataPagamento, DateTimeKind.Utc),
            pagamento.RegistradoPor);
}
