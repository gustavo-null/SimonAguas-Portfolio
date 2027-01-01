using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;

namespace SimonAguas.API.Controllers;

[Authorize]
[ApiController]
[Route("api/entregas")]
public sealed class EntregasController(SimonAguasContexto banco,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null) : ControllerBase
{
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Fortaleza");
    private static (DateTime Inicio, DateTime Fim) Limites(DateOnly dia) =>
        (TimeZoneInfo.ConvertTimeToUtc(dia.ToDateTime(TimeOnly.MinValue), Fuso),
         TimeZoneInfo.ConvertTimeToUtc(dia.AddDays(1).ToDateTime(TimeOnly.MinValue), Fuso));
    private static DateOnly Hoje() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Fuso));

    [HttpGet("resumo")]
    public async Task<IActionResult> Resumo(CancellationToken ct)
    {
        var pendentes = await banco.Vendas.AsNoTracking().CountAsync(v =>
            v.Entrega && v.EntregaAcompanhada && v.DataEntrega == null, ct);
        return Ok(new { pendentes });
    }

    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] DateOnly? dia, CancellationToken ct)
    {
        var referencia = dia ?? Hoje();
        if (referencia == DateOnly.MinValue || referencia == DateOnly.MaxValue || referencia > Hoje())
            return BadRequest("Confira a data.");
        var (inicio, fim) = Limites(referencia);
        var (hoje, amanha) = Limites(Hoje());

        // Entregas pendentes de dias anteriores continuam na lista.
        // Vendas antigas sem acompanhamento aparecem separadamente, quando feitas hoje.
        var lista = await banco.Vendas.AsNoTracking()
            .Where(v => v.Entrega && (
                (v.DataEntrega == null && (v.EntregaAcompanhada ||
                    (v.DataVenda >= hoje && v.DataVenda < amanha))) ||
                (v.DataEntrega >= inicio && v.DataEntrega < fim)))
            .Include(v => v.Cliente)
            .Include(v => v.Itens).ThenInclude(i => i.Produto)
            .Include(v => v.Pagamentos)
            .Include(v => v.ContaReceber)
            .AsSplitQuery()
            .OrderBy(v => v.DataVenda).ThenBy(v => v.Id)
            .ToListAsync(ct);

        return Ok(lista.Select(v => new {
            Venda = VendaServico.ConverterParaDto(v),
            v.Cliente.Endereco,
            v.Cliente.PontoReferencia,
            v.Cliente.Telefone
        }));
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class ConfirmarEntregaAssistenteDto
    {
        public int ClienteId { get; set; }
        public bool Confirmado { get; set; }
    }

    // O assistente usa a mesma confirmação oficial; não altera valores ou estoque.
    [HttpPost("~/api/assistente/entregas/{id:int}/confirmar")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("assistente")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [Consumes("application/json")]
    [RequestSizeLimit(8192)]
    public async Task<IActionResult> ConfirmarAssistente(int id,
        ConfirmarEntregaAssistenteDto dto,
        [FromServices] IWebHostEnvironment ambiente,
        [FromServices] IQuitacaoAssistenteServico sessao,
        CancellationToken ct)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        var usuario = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(usuario))
            return Unauthorized();
        try
        {
            if (!await sessao.SessaoValidaAsync(usuario, ct)) return StatusCode(403);
            if (!dto.Confirmado || dto.ClienteId <= 0 || id <= 0)
                return BadRequest(new { mensagem = "Confirme expressamente a entrega e o cliente." });
            if (!await banco.Vendas.AsNoTracking().AnyAsync(v => v.Id == id &&
                v.ClienteId == dto.ClienteId && v.Entrega && v.EntregaAcompanhada, ct))
                return NotFound();
            return await Confirmar(id, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            return StatusCode(503, new { mensagem = "Confira a confirmação antes de tentar novamente." });
        }
    }

    [HttpPost("{id:int}/confirmar")]
    public async Task<IActionResult> Confirmar(int id, CancellationToken ct)
    {
        var nome = User.Identity?.Name;
        if (string.IsNullOrWhiteSpace(nome)) return Unauthorized();

        var venda = await banco.Vendas.SingleOrDefaultAsync(v => v.Id == id, ct);
        if (venda == null) return NotFound();
        if (!venda.Entrega) return BadRequest("Esta venda é uma retirada.");
        // Repetir a confirmação não muda a data nem o responsável da primeira.
        if (venda.DataEntrega.HasValue) return Ok(new { confirmado = true });

        venda.EntregaAcompanhada = true;
        venda.DataEntrega = DateTime.UtcNow;
        venda.EntreguePor = nome;
        try
        {
            await banco.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Outro aparelho pode ter confirmado enquanto este pedido era processado.
            if (!await banco.Vendas.AsNoTracking().AnyAsync(v => v.Id == id && v.DataEntrega != null, ct))
                return Conflict(new { mensagem = "A venda mudou. Atualize a lista." });
        }
        return Ok(new { confirmado = true });
    }
}
