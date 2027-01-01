using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Clientes;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;

namespace SimonAguas.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ClientesController : ControllerBase
{
    private readonly SimonAguasContexto _contexto;
    private readonly ClienteCadastroServico _cadastro;

    public ClientesController(SimonAguasContexto contexto, ClienteCadastroServico? cadastro = null)
    {
        _contexto = contexto;
        _cadastro = cadastro ?? new ClienteCadastroServico(contexto);
    }

    // GET: api/clientes
    [HttpGet]
    public async Task<ActionResult<List<ClienteDto>>> Listar()
    {
        var clientes = await _contexto.Clientes
            .AsNoTracking()
            .Where(c => c.Ativo)
            .OrderBy(c => c.Nome)
            .Select(c => new ClienteDto
            {
                Id = c.Id,
                IdSincronizacao = c.IdSincronizacao,
                Nome = c.Nome,
                Telefone = c.Telefone,
                Endereco = c.Endereco,
                PontoReferencia = c.PontoReferencia,
                Ativo = c.Ativo,
                DataCadastro = c.DataCadastro
            }).ToListAsync();

        return Ok(clientes);
    }

    // GET: api/clientes/{id}
    [HttpGet("{id:int}")]
    public async Task<ActionResult<ClienteDto>> BuscarPorId(int id)
    {
        var cliente = await _contexto.Clientes
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id);
        if (cliente == null)
            return NotFound();
        return Ok(ConverterParaDto(cliente));
    }

    // POST: api/clientes
    [HttpPost]
    public async Task<ActionResult<ClienteDto>> Criar(CriarClienteDto dto)
    {
        var resultado = await _cadastro.CriarAsync(dto);
        if (resultado.Erro is not null)
            return BadRequest(resultado.Erro);
        if (resultado.Cliente is null)
            return Problem("Não foi possível cadastrar o cliente.");

        var resposta = ConverterParaDto(resultado.Cliente);
        if (resultado.JaExistia)
            return Ok(resposta);
        return CreatedAtAction(nameof(BuscarPorId),
            new { id = resposta.Id }, resposta);
    }

    // PUT: api/clientes/{id}
    [HttpPut("{id:int}")]
    public async Task<ActionResult<ClienteDto>> Atualizar(int id, AtualizarClienteDto dto)
    {
        var cliente = await _contexto.Clientes
            .FirstOrDefaultAsync(c => c.Id == id && c.Ativo);
        if (cliente == null)
            return NotFound("Cliente não encontrado.");
        cliente.Nome = dto.Nome.Trim();
        cliente.Telefone = dto.Telefone?.Trim();
        cliente.Endereco = dto.Endereco?.Trim();
        cliente.PontoReferencia = dto.PontoReferencia?.Trim();
        await _contexto.SaveChangesAsync();
        return Ok(ConverterParaDto(cliente));
    }

    // DELETE: api/clientes/{id}
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Desativar(int id)
    {
        var cliente = await _contexto.Clientes
            .FirstOrDefaultAsync(c => c.Id == id);
        if (cliente == null)
            return NotFound("Cliente não encontrado.");
        if (!cliente.Ativo)
            return NoContent();
        cliente.Ativo = false;
        await _contexto.SaveChangesAsync();
        return NoContent();
    }

    private static ClienteDto ConverterParaDto(Cliente cliente) => new()
    {
        Id = cliente.Id,
        IdSincronizacao = cliente.IdSincronizacao,
        Nome = cliente.Nome,
        Telefone = cliente.Telefone,
        Endereco = cliente.Endereco,
        PontoReferencia = cliente.PontoReferencia,
        Ativo = cliente.Ativo,
        DataCadastro = cliente.DataCadastro
    };
}
