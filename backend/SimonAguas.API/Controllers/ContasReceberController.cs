using Microsoft.AspNetCore.Mvc;
using SimonAguas.API.DTOs.ContasReceber;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;

namespace SimonAguas.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ContasReceberController : ControllerBase
{
    private readonly ContaReceberServico _contaReceberServico;

    public ContasReceberController(
        ContaReceberServico contaReceberServico)
    {
        _contaReceberServico = contaReceberServico;
    }

    // GET: api/contasreceber
    [HttpGet]
    public async Task<ActionResult<List<ContaReceberDto>>> Listar(
        [FromQuery] int? clienteId,
        [FromQuery] TipoPendencia? tipoPendencia)
    {
        if (clienteId.HasValue && clienteId.Value <= 0)
            return BadRequest("Identificador de cliente inválido.");

        if (tipoPendencia.HasValue &&
            !Enum.IsDefined(tipoPendencia.Value))
        {
            return BadRequest("Tipo de pendência inválido.");
        }

        var contas = await _contaReceberServico.ListarAsync(
            clienteId, tipoPendencia);

        return Ok(contas);
    }

    // GET: api/contasreceber/{id}
    [HttpGet("{id:int}")]
    public async Task<ActionResult<ContaReceberDto>> BuscarPorId(
        int id)
    {
        var conta = await _contaReceberServico
            .BuscarPorIdAsync(id);

        if (conta == null)
            return NotFound("Conta a receber não encontrada.");

        return Ok(conta);
    }

    // POST: api/contasreceber/venda/{vendaId}/pagamentos
    [HttpPost("venda/{vendaId:int}/pagamentos")]
    public async Task<IActionResult> RegistrarPagamento(
        int vendaId, RegistrarPagamentoDto dto)
    {
        if (vendaId <= 0)
            return BadRequest("Identificador de venda inválido.");

        var resultado = await _contaReceberServico
            .RegistrarPagamentoAsync(vendaId, dto);

        if (resultado.Erro != null)
            return BadRequest(resultado.Erro);

        if (resultado.Pagamento == null)
            return Problem("Não foi possível registrar o pagamento.");

        var pagamento = resultado.Pagamento;

        var resposta = new
        {
            pagamento.Id,
            pagamento.RegistradoPor,
            pagamento.IdSincronizacao,
            pagamento.VendaId,
            pagamento.Valor,

            FormaPagamento =
                pagamento.FormaPagamento.ToString(),

            DataPagamento = DateTime.SpecifyKind(
                pagamento.DataPagamento,
                DateTimeKind.Utc),

            JaExistia = resultado.JaExistia,

            Mensagem = resultado.JaExistia
                ? "Pagamento já registrado."
                : "Pagamento registrado com sucesso."
        };

        if (resultado.JaExistia)
            return Ok(resposta);

        return StatusCode(201, resposta);
    }
}
