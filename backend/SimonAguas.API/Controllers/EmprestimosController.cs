using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SimonAguas.API.DTOs.Emprestimos;
using SimonAguas.API.Servicos;

namespace SimonAguas.API.Controllers;

[ApiController]
[Authorize]
[Route("api/emprestimos")]
public sealed class EmprestimosController(EmprestimoServico servico) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(int? clienteId = null, int? produtoId = null,
        bool incluirEncerrados = false)
    {
        if (clienteId <= 0 || produtoId <= 0) return BadRequest("Filtro inválido.");
        return Ok(await servico.ListarAsync(clienteId, produtoId, incluirEncerrados));
    }

    [HttpGet("resumo")]
    public async Task<IActionResult> Resumo(int? clienteId = null, int? produtoId = null)
    {
        if (clienteId <= 0 || produtoId <= 0) return BadRequest("Filtro inválido.");
        var abertos = await servico.ListarAsync(clienteId, produtoId);
        return Ok(abertos.GroupBy(e => new { e.ClienteId, e.NomeCliente, e.Telefone,
            e.ProdutoId, e.NomeProduto }).Select(g => new
        {
            g.Key.ClienteId, g.Key.NomeCliente, g.Key.Telefone, g.Key.ProdutoId, g.Key.NomeProduto,
            saldo = g.Sum(e => (long)e.Saldo),
            diasMaisAntigo = g.Max(e => e.DiasEmprestado),
            semData = g.Count(e => e.DataEmprestimo == null),
            emprestimos = g.Select(e => new { e.Id, e.IdSincronizacao, e.DataEmprestimo, e.Saldo })
        }));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Buscar(int id)
    {
        var e = (await servico.ListarAsync(incluirEncerrados: true, id: id)).SingleOrDefault();
        if (e == null) return NotFound();
        return Ok(e);
    }

    [HttpPost("anotacoes")]
    [Consumes("application/json")]
    public async Task<IActionResult> Anotar(AnotacaoDto dto) =>
        await Responder(await servico.AnotarAsync(dto));

    [HttpPost("{id:int}/devolucoes")]
    [Consumes("application/json")]
    public async Task<IActionResult> Devolver(int id, DevolverDto dto) =>
        await Responder(await servico.DevolverAsync(id, dto));

    private async Task<IActionResult> Responder(ResultadoEmprestimo resultado)
    {
        if (resultado.EmprestimoId is not int id)
            return StatusCode(resultado.Codigo, new { mensagem = resultado.Erro });
        var registro = (await servico.ListarAsync(incluirEncerrados: true, id: id)).Single();
        return StatusCode(resultado.Codigo, new { jaExistia = resultado.Codigo == 200, emprestimo = registro });
    }
}
