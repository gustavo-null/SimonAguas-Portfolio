using Microsoft.AspNetCore.Mvc;
using SimonAguas.API.DTOs.Estoque;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;

namespace SimonAguas.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class EstoqueController : ControllerBase
{
    private readonly EstoqueServico _estoqueServico;

    public EstoqueController(EstoqueServico estoqueServico)
    {
        _estoqueServico = estoqueServico;
    }

    // GET: api/estoque
    [HttpGet]
    public async Task<ActionResult<List<MovimentacaoEstoqueDto>>> Listar(
        [FromQuery] int? produtoId,
        [FromQuery] TipoMovimentacao? tipo,
        [FromQuery] DateOnly? dataInicio,
        [FromQuery] DateOnly? dataFim)
    {
        if (produtoId.HasValue && produtoId.Value <= 0)
            return BadRequest("Identificador de produto inválido.");

        if (tipo.HasValue && !Enum.IsDefined(tipo.Value))
            return BadRequest("Tipo de movimentação inválido.");

        if (dataInicio.HasValue && dataFim.HasValue &&
            dataInicio.Value > dataFim.Value)
        {
            return BadRequest(
                "A data inicial não pode ser posterior à data final.");
        }

        var movimentacoes = await _estoqueServico.ListarAsync(
            produtoId,
            tipo,
            dataInicio,
            dataFim);

        return Ok(movimentacoes);
    }

    // GET: api/estoque/{id}
    [HttpGet("{id:int}")]
    public async Task<ActionResult<MovimentacaoEstoqueDto>>
        BuscarPorId(int id)
    {
        var movimentacao = await _estoqueServico
            .BuscarPorIdAsync(id);

        if (movimentacao == null)
            return NotFound("Movimentação não encontrada.");

        return Ok(movimentacao);
    }

    // GET: api/estoque/resumo-semanal
    [HttpGet("resumo-semanal")]
    public async Task<ActionResult<List<ResumoEstoqueDto>>>
        ResumoSemanal([FromQuery] DateOnly? dataReferencia)
    {
        if (dataReferencia.HasValue &&
            dataReferencia.Value > new DateOnly(9999, 12, 26))
        {
            return BadRequest("Data de referência inválida.");
        }

        var resumo = await _estoqueServico
            .ResumoSemanalAsync(dataReferencia);

        return Ok(resumo);
    }

    // POST: api/estoque/entradas
    [HttpPost("entradas")]
    public async Task<ActionResult<MovimentacaoEstoqueDto>>
        RegistrarEntrada(RegistrarEntradaDto dto)
    {
        var resultado = await _estoqueServico
            .RegistrarEntradaAsync(dto);

        if (resultado.Erro != null)
            return BadRequest(resultado.Erro);

        if (resultado.Movimentacao == null)
            return Problem("Não foi possível registrar a entrada.");

        if (resultado.JaExistia)
            return Ok(resultado.Movimentacao);

        return CreatedAtAction(
            nameof(BuscarPorId),
            new { id = resultado.Movimentacao.Id },
            resultado.Movimentacao
        );
    }
}