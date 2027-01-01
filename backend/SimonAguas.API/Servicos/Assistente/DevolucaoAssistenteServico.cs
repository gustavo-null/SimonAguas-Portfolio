using Microsoft.Extensions.Options;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Emprestimos;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

// Projeções da consulta: sem telefone, endereço ou histórico desnecessário.
public sealed record EmprestimoDevolucaoAssistenteDto(
    int Id, int ProdutoId, string NomeProduto, int? VendaId,
    DateOnly? DataEmprestimo, int Quantidade, int Saldo);

public sealed record ResultadoEmprestimosDevolucaoAssistente(
    ClienteConfirmadoDto? Cliente,
    IReadOnlyList<EmprestimoDevolucaoAssistenteDto> Emprestimos,
    string? Erro);

public sealed record ResultadoPreparacaoDevolucaoAssistente(
    DadosDevolucaoHttpAssistente? Dados, string? Erro);

// Fatos persistentes da devolução. O saldo atual não é um fato histórico
// desta operação e não integra o comprovante recuperável.
public sealed record RegistroDevolucaoAssistenteDto(
    int Id, Guid IdSincronizacao, int EmprestimoId,
    int ClienteId, int ProdutoId, int Quantidade,
    DateTime DataDevolucao, string? RegistradoPor);

public sealed record ResultadoRegistroDevolucaoAssistente(
    RegistroDevolucaoAssistenteDto? Devolucao, string? Erro, bool JaExistia);

public interface IDevolucaoAssistenteServico
{
    Task<bool> SessaoValidaAsync(string usuarioId, CancellationToken token);
    Task<ResultadoBuscaClienteDto> BuscarClienteAsync(
        string? nome, string? telefone, CancellationToken token);
    Task<ResultadoEmprestimosDevolucaoAssistente> ConsultarEmprestimosAsync(
        ConsultarEmprestimosDevolucaoHttpDto dto, CancellationToken token);
    Task<ResultadoPreparacaoDevolucaoAssistente> PrepararAsync(
        PrepararDevolucaoHttpDto dto, CancellationToken token);
    Task<ResultadoRegistroDevolucaoAssistente> RegistrarAsync(
        RevisaoDevolucaoHttpAssistente revisao, CancellationToken token);
    Task<RegistroDevolucaoAssistenteDto?> RecuperarAsync(
        string usuarioId, Guid id, CancellationToken token);
}

// A escrita permanece no serviço oficial de empréstimos.
internal sealed class DevolucaoAssistenteServico(
    SimonAguasContexto banco,
    ConsultaClienteAssistenteServico clientes,
    OperacoesPendentesAssistenteServico operacoes,
    EmprestimoServico emprestimos,
    IHttpContextAccessor acesso,
    SignInManager<IdentityUser> login,
    UserManager<IdentityUser> usuarios,
    IWebHostEnvironment ambiente,
    UsuariosAutorizados autorizados,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null) : IDevolucaoAssistenteServico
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

    public async Task<ResultadoEmprestimosDevolucaoAssistente> ConsultarEmprestimosAsync(
        ConsultarEmprestimosDevolucaoHttpDto dto, CancellationToken token)
    {
        var cliente = await ConfirmarClienteAsync(
            dto.Nome, dto.Telefone, dto.ClienteId, dto.ClienteConfirmado, token);
        if (cliente is null)
            return new(null, [], "Confirme um cliente ativo da busca atual.");

        var abertos = await operacoes.EmprestimosAsync(cliente.Id);
        token.ThrowIfCancellationRequested();
        return new(cliente, abertos.Select(e => new EmprestimoDevolucaoAssistenteDto(
            e.Id, e.ProdutoId, e.NomeProduto, e.VendaId,
            e.DataEmprestimo, e.Quantidade, e.Saldo)).ToList(), null);
    }

    public async Task<ResultadoPreparacaoDevolucaoAssistente> PrepararAsync(
        PrepararDevolucaoHttpDto dto, CancellationToken token)
    {
        if (!dto.Recebido || dto.EmprestimoId <= 0 || dto.ProdutoId <= 0 ||
            dto.SaldoConferido <= 0 || dto.Quantidade <= 0 ||
            dto.Quantidade > dto.SaldoConferido)
            return new(null, "Confirme os garrafões efetivamente recebidos, a marca e a quantidade.");

        var cliente = await ConfirmarClienteAsync(
            dto.Nome, dto.Telefone, dto.ClienteId, dto.ClienteConfirmado, token);
        if (cliente is null)
            return new(null, "Confirme um cliente ativo da busca atual.");

        var emprestimo = (await emprestimos.ListarAsync(
            clienteId: cliente.Id, id: dto.EmprestimoId)).SingleOrDefault();
        token.ThrowIfCancellationRequested();

        if (emprestimo is null || emprestimo.IdSincronizacao == Guid.Empty)
            return new(null, "Empréstimo não localizado, encerrado ou inválido.");
        if (emprestimo.ProdutoId != dto.ProdutoId)
            return new(null, "A marca recebida não corresponde à marca do empréstimo.");
        if (emprestimo.Saldo != dto.SaldoConferido)
            return new(null, "O saldo mudou. Consulte e confira novamente.");

        var pedido = CriarDeclaracaoOperador(emprestimo.NomeProduto, dto.Quantidade);
        var erro = RegrasOperacoesPendentesAssistente.ConferirDevolucao(
            pedido, cliente, emprestimo, dto.Quantidade);
        if (erro is not null)
            return new(null, erro);

        return new(new DadosDevolucaoHttpAssistente(
            cliente.Id, cliente.Nome, emprestimo.Id, emprestimo.IdSincronizacao,
            emprestimo.ProdutoId, emprestimo.NomeProduto,
            emprestimo.Saldo, dto.Quantidade), null);
    }

    public async Task<ResultadoRegistroDevolucaoAssistente> RegistrarAsync(
        RevisaoDevolucaoHttpAssistente revisao, CancellationToken token)
    {
        var usuarioId = acesso.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(usuarioId) ||
            !await SessaoValidaAsync(usuarioId, token))
            return new(null, "Sessão autenticada obrigatória.", false);

        var dados = revisao.Dados;
        var emprestimo = (await emprestimos.ListarAsync(
            clienteId: dados.ClienteId, id: dados.EmprestimoId)).SingleOrDefault();
        token.ThrowIfCancellationRequested();

        if (emprestimo is null ||
            emprestimo.IdSincronizacao != dados.EmprestimoIdSincronizacao ||
            emprestimo.ClienteId != dados.ClienteId ||
            emprestimo.NomeCliente != dados.NomeCliente ||
            emprestimo.ProdutoId != dados.ProdutoId ||
            emprestimo.NomeProduto != dados.NomeProduto ||
            emprestimo.Saldo != dados.SaldoPendente)
            return new(null, "Empréstimo alterado. Consulte novamente antes de confirmar.", false);

        var cliente = new ClienteConfirmadoDto(dados.ClienteId, dados.NomeCliente, null, null);
        var pedido = CriarDeclaracaoOperador(dados.NomeProduto, dados.Quantidade);
        var erro = RegrasOperacoesPendentesAssistente.ConferirDevolucao(
            pedido, cliente, emprestimo, dados.Quantidade);
        if (erro is not null)
            return new(null, erro, false);

        // O serviço existente revalida cliente, saldo e marca; a escrita
        // oficial aplica a baixa e o histórico juntos, com controle de concorrência.
        var resultado = await operacoes.DevolverAsync(
            pedido, cliente, emprestimo, dados.Quantidade, revisao.Id);
        if (resultado.Codigo is not (200 or 201))
            return new(null, resultado.Erro ?? "Devolução bloqueada.", false);

        // Não fabricar comprovantes: recuperar a devolução efetivamente persistida.
        // Mesmo que o saldo mude depois, os fatos desta devolução são preservados.
        var registro = await BuscarRegistroAsync(usuarioId, revisao.Id, token);
        if (registro is null || registro.EmprestimoId != dados.EmprestimoId ||
            registro.ClienteId != dados.ClienteId || registro.ProdutoId != dados.ProdutoId ||
            registro.Quantidade != dados.Quantidade)
            return new(null, "Resultado não confirmado. Consulte a confirmação antes de tentar novamente.", false);

        return new(registro, null, resultado.Codigo == 200);
    }

    public async Task<RegistroDevolucaoAssistenteDto?> RecuperarAsync(
        string usuarioId, Guid id, CancellationToken token)
    {
        if (id == Guid.Empty || !await SessaoValidaAsync(usuarioId, token))
            return null;
        return await BuscarRegistroAsync(usuarioId, id, token);
    }

    private async Task<RegistroDevolucaoAssistenteDto?> BuscarRegistroAsync(
        string usuarioId, Guid id, CancellationToken token)
    {
        var registro = await banco.DevolucoesGarrafao.AsNoTracking()
            .Where(d => d.IdSincronizacao == id && d.ResponsavelId == usuarioId)
            .Select(d => new RegistroDevolucaoAssistenteDto(
                d.Id, d.IdSincronizacao, d.EmprestimoId,
                d.Emprestimo.ClienteId, d.Emprestimo.ProdutoId,
                d.Quantidade, d.DataDevolucao, d.RegistradoPor))
            .SingleOrDefaultAsync(token);
        return registro is null ? null : registro with
        {
            DataDevolucao = DateTime.SpecifyKind(registro.DataDevolucao, DateTimeKind.Utc)
        };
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
        string marca, int quantidade) => new()
    {
        Intencao = "devolver_garrafao",
        SituacaoDevolucao = "declarado_realizado",
        MarcaDevolucao = marca,
        QuantidadeDevolucao = quantidade
    };
}
