using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Produtos;

namespace SimonAguas.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ProdutosController : ControllerBase
{
    private readonly SimonAguasContexto _contexto;

    public ProdutosController(SimonAguasContexto contexto)
    {
        _contexto = contexto;
    }

    // GET: api/produtos
    [HttpGet]
    public async Task<ActionResult<List<ProdutoDto>>> Listar()
    {
        var produtos = await _contexto.Produtos
            .AsNoTracking()
            .Where(p => p.Ativo)
            .OrderBy(p => p.Nome)
            .Select(p => new ProdutoDto
            {
                Id = p.Id,
                IdSincronizacao = p.IdSincronizacao,
                Nome = p.Nome,
                PrecoTroca = p.PrecoTroca,
                AdicionalTransferencia = p.AdicionalTransferencia,
                PrecoCompleto = p.PrecoCompleto,
                ControlaEstoque = p.ControlaEstoque,
                Ativo = p.Ativo
            })
            .ToListAsync();

        return Ok(produtos);
    }

    // PUT: api/produtos/{id}/precos
[HttpPut("{id:int}/precos")]
public async Task<IActionResult> AtualizarPrecos(
    int id, AtualizarPrecosDto dto)
{
    var produto = await _contexto.Produtos
        .FirstOrDefaultAsync(p => p.Id == id && p.Ativo);

    if (produto == null)
        return NotFound("Produto não encontrado.");

    if (produto.PrecoCompleto.HasValue != dto.PrecoCompleto.HasValue)
        return BadRequest("A modalidade de preço deve ser mantida.");

    if (dto.PrecoTroca != decimal.Round(dto.PrecoTroca, 2) ||
        (dto.PrecoCompleto.HasValue &&
         dto.PrecoCompleto.Value != decimal.Round(dto.PrecoCompleto.Value, 2)))
        return BadRequest("Informe preços com até duas casas decimais.");

    var adicional = dto.AdicionalTransferencia ?? produto.AdicionalTransferencia;
    if (adicional <= 0 || adicional != decimal.Round(adicional, 2) ||
        dto.PrecoTroca + adicional > 9999999999.99m)
        return BadRequest("Confira o adicional e o preço final da transferência.");

    produto.AdicionalTransferencia = adicional;
    produto.PrecoTroca = dto.PrecoTroca;
    produto.PrecoCompleto = dto.PrecoCompleto;

    await _contexto.SaveChangesAsync();

    return NoContent();
}

}
