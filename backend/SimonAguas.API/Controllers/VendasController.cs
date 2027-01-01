using Microsoft.AspNetCore.Mvc;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Servicos;

namespace SimonAguas.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class VendasController : ControllerBase
{
    private readonly VendaServico _vendaServico;

    public VendasController(VendaServico vendaServico)
    {
        _vendaServico = vendaServico;
    }

    // GET: api/vendas
    // GET: api/vendas?clienteId=2
    [HttpGet]
    public async Task<ActionResult<List<VendaDto>>> Listar(
        [FromQuery] int? clienteId)
    {
        if (clienteId.HasValue && clienteId.Value <= 0)
            return BadRequest("Identificador de cliente inválido.");

        var vendas = await _vendaServico.ListarAsync(clienteId);

        return Ok(vendas);
    }

    // GET: api/vendas/{id}
    [HttpGet("{id:int}")]
    public async Task<ActionResult<VendaDto>> BuscarPorId(int id)
    {
        var venda = await _vendaServico.BuscarPorIdAsync(id);

        if (venda == null)
            return NotFound("Venda não encontrada.");

        return Ok(venda);
    }

    // POST: api/vendas
    [HttpPost]
    public async Task<ActionResult<VendaDto>> Registrar(
        CriarVendaDto dto)
    {
        var resultado = await _vendaServico.RegistrarAsync(dto);

        if (resultado.Erro != null)
            return BadRequest(resultado.Erro);

        if (resultado.Venda == null)
            return Problem("Não foi possível registrar a venda.");

        var resposta = VendaServico.ConverterParaDto(
            resultado.Venda);

        if (resultado.JaExistia)
            return Ok(resposta);

        return CreatedAtAction(
            nameof(BuscarPorId),
            new { id = resposta.Id },
            resposta
        );
    }
}