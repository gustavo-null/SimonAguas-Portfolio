using Microsoft.AspNetCore.Mvc;
using SimonAguas.API.DTOs.Relatorios;
using SimonAguas.API.Servicos;

namespace SimonAguas.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class RelatoriosController : ControllerBase
{
    private readonly RelatorioServico _servico;

    public RelatoriosController(RelatorioServico servico)
    {
        _servico = servico;
    }

    // GET: api/relatorios/diario
    [HttpGet("diario")]
    public async Task<ActionResult<ResumoFinanceiroDto>> Diario(
        [FromQuery] DateOnly? data = null)
    {
        var resumo = await _servico.ObterResumoDiarioAsync(data);

        return Ok(resumo);
    }

    // GET: api/relatorios/semanal
    [HttpGet("semanal")]
    public async Task<ActionResult<ResumoFinanceiroDto>> Semanal(
        [FromQuery] DateOnly? data = null)
    {
        var resumo = await _servico.ObterResumoSemanalAsync(data);

        return Ok(resumo);
    }

    // GET: api/relatorios/mensal
    [HttpGet("mensal")]
    public async Task<ActionResult<ResumoFinanceiroDto>> Mensal(
        [FromQuery] DateOnly? data = null)
    {
        var resumo = await _servico.ObterResumoMensalAsync(data);

        return Ok(resumo);
    }

    // GET: api/relatorios/periodo
    [HttpGet("periodo")]
    public async Task<ActionResult<ResumoFinanceiroDto>> Periodo(
        [FromQuery] DateOnly? dataInicio,
        [FromQuery] DateOnly? dataFim)
    {
        if (!dataInicio.HasValue || !dataFim.HasValue)
            return BadRequest(
                "Informe a data inicial e a data final.");

        if (dataInicio.Value > dataFim.Value)
            return BadRequest(
                "A data inicial não pode ser maior que a data final.");

        if (dataFim.Value == DateOnly.MaxValue)
            return BadRequest("Data final inválida.");

        var resumo = await _servico.ObterResumoAsync(
            dataInicio.Value,
            dataFim.Value);

        return Ok(resumo);
    }
}