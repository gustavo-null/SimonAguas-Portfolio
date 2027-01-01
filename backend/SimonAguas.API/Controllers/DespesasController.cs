using Microsoft.AspNetCore.Mvc;
using SimonAguas.API.DTOs.Despesas;
using SimonAguas.API.Servicos;

namespace SimonAguas.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class DespesasController : ControllerBase
{
    private readonly DespesaServico _despesaServico;

    public DespesasController(DespesaServico despesaServico)
    {
        _despesaServico = despesaServico;
    }

    // GET: api/despesas/categorias
    [HttpGet("categorias")]
    public async Task<ActionResult<List<CategoriaDespesaDto>>>
        ListarCategorias()
    {
        var categorias = await _despesaServico
            .ListarCategoriasAsync();

        return Ok(categorias);
    }

    // GET: api/despesas
    [HttpGet]
    public async Task<ActionResult<List<DespesaDto>>> Listar(
        [FromQuery] int? categoriaDespesaId,
        [FromQuery] DateOnly? dataInicio,
        [FromQuery] DateOnly? dataFim)
    {
        if (categoriaDespesaId.HasValue &&
            categoriaDespesaId.Value <= 0)
        {
            return BadRequest("Identificador de categoria inválido.");
        }

        if (dataInicio.HasValue && dataFim.HasValue &&
            dataInicio.Value > dataFim.Value)
        {
            return BadRequest(
                "A data inicial não pode ser posterior à data final.");
        }

        var despesas = await _despesaServico.ListarAsync(
            categoriaDespesaId,
            dataInicio,
            dataFim);

        return Ok(despesas);
    }

    // GET: api/despesas/{id}
    [HttpGet("{id:int}")]
    public async Task<ActionResult<DespesaDto>> BuscarPorId(
        int id)
    {
        var despesa = await _despesaServico
            .BuscarPorIdAsync(id);

        if (despesa == null)
            return NotFound("Despesa não encontrada.");

        return Ok(despesa);
    }

    // POST: api/despesas
    [HttpPost]
    public async Task<ActionResult<DespesaDto>> Registrar(
        CriarDespesaDto dto)
    {
        var resultado = await _despesaServico
            .RegistrarAsync(dto);

        if (resultado.Erro != null)
            return BadRequest(resultado.Erro);

        if (resultado.Despesa == null)
            return Problem("Não foi possível registrar a despesa.");

        if (resultado.JaExistia)
            return Ok(resultado.Despesa);

        return CreatedAtAction(
            nameof(BuscarPorId),
            new { id = resultado.Despesa.Id },
            resultado.Despesa
        );
    }
}