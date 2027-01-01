using Microsoft.Extensions.Options;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Servicos.Assistente;

namespace SimonAguas.API.Controllers;

[ApiController]
[Authorize]
[AutoValidateAntiforgeryToken]
[EnableRateLimiting("assistente")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(65536)]
[Route("api/assistente/devolucoes")]
public sealed class AssistenteDevolucoesController(
    IWebHostEnvironment ambiente,
    IDevolucaoAssistenteServico servico,
    DevolucoesHttpAssistenteServico revisoes,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null) : ControllerBase
{
    private string Usuario => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    [HttpPost("clientes/buscar")]
    [Consumes("application/json")]
    public Task<IActionResult> BuscarCliente(
        BuscarClienteDevolucaoHttpDto dto, CancellationToken token) => Executar(
        async () => Ok(await servico.BuscarClienteAsync(dto.Nome, dto.Telefone, token)), token);

    [HttpPost("emprestimos")]
    [Consumes("application/json")]
    public Task<IActionResult> ConsultarEmprestimos(
        ConsultarEmprestimosDevolucaoHttpDto dto, CancellationToken token) => Executar(async () =>
    {
        if (!dto.ClienteConfirmado || dto.ClienteId <= 0)
            return BadRequest(new { mensagem = "Confirme expressamente o cliente." });

        var resultado = await servico.ConsultarEmprestimosAsync(dto, token);
        if (resultado.Cliente is null)
            return UnprocessableEntity(new { mensagem = resultado.Erro });

        return Ok(new
        {
            cliente = new { resultado.Cliente.Id, resultado.Cliente.Nome },
            emprestimos = resultado.Emprestimos,
            totalPendente = resultado.Emprestimos.Sum(e => (long)e.Saldo),
            somenteConsulta = true
        });
    }, token);

    [HttpPost("revisar")]
    [Consumes("application/json")]
    public Task<IActionResult> Revisar(
        PrepararDevolucaoHttpDto dto, CancellationToken token) => Executar(async () =>
    {
        if (!dto.ClienteConfirmado || dto.ClienteId <= 0 ||
            dto.EmprestimoId <= 0 || !dto.Recebido || dto.ProdutoId <= 0 ||
            dto.SaldoConferido <= 0 || dto.Quantidade <= 0 ||
            dto.Quantidade > dto.SaldoConferido)
            return BadRequest(new
            {
                mensagem = "Confirme o cliente, a marca, o saldo e a quantidade efetivamente recebida."
            });

        var resultado = await servico.PrepararAsync(dto, token);
        if (resultado.Dados is null)
            return UnprocessableEntity(new { mensagem = resultado.Erro });

        token.ThrowIfCancellationRequested();
        var revisao = revisoes.Criar(Usuario, resultado.Dados);
        if (revisao is null)
            return StatusCode(429, new
            {
                mensagem = "Limite de revisões abertas. Descarte uma ou aguarde a expiração."
            });

        return RespostaRevisao(revisao);
    }, token);

    [HttpGet("revisoes/{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken token) => Executar(() =>
    {
        var revisao = revisoes.Obter(Usuario, id);
        return Task.FromResult(revisao is null ? Ausente() : RespostaRevisao(revisao));
    }, token);

    [HttpDelete("revisoes/{id:guid}")]
    public Task<IActionResult> Descartar(
        Guid id, CancellationToken token, [FromQuery] long versao = 0) => Executar(() =>
    {
        if (versao <= 0)
            return Task.FromResult<IActionResult>(
                BadRequest(new { mensagem = "Informe a versão da revisão." }));

        return Task.FromResult<IActionResult>(revisoes.Descartar(Usuario, id, versao) switch
        {
            ResultadoConsumoDevolucao.Ok => NoContent(),
            ResultadoConsumoDevolucao.Conflito => Conflito(),
            _ => Ausente()
        });
    }, token);

    [HttpPost("registrar")]
    [Consumes("application/json")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Registrar(
        ConfirmarDevolucaoHttpDto dto, CancellationToken token) => Executar(async () =>
    {
        if (!dto.Confirmado || dto.DevolucaoId == Guid.Empty || dto.Versao <= 0)
            return BadRequest(new { mensagem = "Confirme explicitamente a revisão da devolução." });

        token.ThrowIfCancellationRequested();
        var consumo = revisoes.Consumir(Usuario, dto.DevolucaoId, dto.Versao, out var revisao);
        if (consumo == ResultadoConsumoDevolucao.Conflito)
            return Conflito();
        if (consumo != ResultadoConsumoDevolucao.Ok || revisao is null)
            return Ausente();

        // A revisão foi consumida de forma atômica, inclusive se a
        // escrita falhar. Não há nova tentativa automática.
        var registro = await servico.RegistrarAsync(revisao, token);
        if (registro.Devolucao is null)
            return UnprocessableEntity(new
            {
                mensagem = registro.Erro ?? "Não foi possível registrar a devolução.",
                idSincronizacao = revisao.Id
            });

        return RespostaDevolucao(registro.Devolucao, registro.JaExistia);
    }, token);

    [HttpGet("confirmacoes/{id:guid}")]
    public Task<IActionResult> Recuperar(Guid id, CancellationToken token) => Executar(async () =>
    {
        if (id == Guid.Empty)
            return BadRequest(new { mensagem = "Identificador inválido." });

        var devolucao = await servico.RecuperarAsync(Usuario, id, token);
        if (devolucao is null)
            return NotFound(new
            {
                mensagem = "Confirmação não encontrada. Isso não comprova que a operação falhou."
            });

        return RespostaDevolucao(devolucao, true);
    }, token);

    private IActionResult RespostaRevisao(RevisaoDevolucaoHttpAssistente revisao) => Ok(new
    {
        devolucaoId = revisao.Id,
        versao = revisao.Versao,
        expiraEm = revisao.ExpiraEm,
        clienteId = revisao.Dados.ClienteId,
        nomeCliente = revisao.Dados.NomeCliente,
        emprestimoId = revisao.Dados.EmprestimoId,
        produtoId = revisao.Dados.ProdutoId,
        nomeProduto = revisao.Dados.NomeProduto,
        saldoPendente = revisao.Dados.SaldoPendente,
        quantidade = revisao.Dados.Quantidade,
        saldoPrevisto = revisao.Dados.SaldoPendente - revisao.Dados.Quantidade,
        precisaConfirmar = true,
        somenteRevisao = true
    });

    private IActionResult RespostaDevolucao(
        RegistroDevolucaoAssistenteDto devolucao, bool jaExistia) => Ok(new
        {
            devolucaoId = devolucao.IdSincronizacao,
            registroDevolucaoId = devolucao.Id,
            idSincronizacao = devolucao.IdSincronizacao,
            situacao = jaExistia ? "ja_registrada" : "registrada",
            mensagem = jaExistia ? "Devolução existente recuperada." : "Devolução registrada.",
            devolucao,
            finalizado = true
        });

    private IActionResult Ausente() => NotFound(new
    {
        mensagem = "Revisão inexistente, expirada ou consumida. Em caso de dúvida, consulte a confirmação pelo identificador."
    });

    private IActionResult Conflito() => Conflict(new
    {
        mensagem = "A revisão mudou. Confira novamente os dados antes de confirmar."
    });

    private async Task<IActionResult> Executar(
        Func<Task<IActionResult>> acao, CancellationToken token)
    {
        try
        {
            if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente))
                return NotFound();

            if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(Usuario))
                return Unauthorized();

            if (!await servico.SessaoValidaAsync(Usuario, token))
                return StatusCode(403);

            return await acao();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return StatusCode(503, new
            {
                mensagem = "Não foi possível concluir a operação. Verifique a confirmação antes de tentar novamente."
            });
        }
    }
}
