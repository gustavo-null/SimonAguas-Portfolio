using SimonAguas.API.Servicos.Assistente;
using Microsoft.Extensions.Options;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SimonAguas.API.DTOs.Estoque;
using SimonAguas.API.Servicos;

namespace SimonAguas.API.Controllers;

[ApiController]
[Authorize]
[ValidateAntiForgeryToken]
[Route("api/assistente/compras")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("assistente")]
public sealed class AssistenteComprasController(
    IWebHostEnvironment ambiente, EstoqueServico estoque,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null) : ControllerBase
{
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Fortaleza");

    private string? Usuario() => User.Identity?.IsAuthenticated == true
        ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;

    [HttpPost("registrar")]
    [Consumes("application/json")]
    [RequestSizeLimit(8192)]
    public async Task<IActionResult> Registrar(ConfirmarCompraDto dto)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        var usuario = Usuario();
        if (string.IsNullOrWhiteSpace(usuario)) return Unauthorized();
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Fuso));
        if (!dto.Confirmado || dto.IdSincronizacao == Guid.Empty ||
            dto.ProdutoId <= 0 || dto.Quantidade <= 0 || dto.CustoUnitario <= 0 ||
            dto.CustoUnitario > 9999999999.99m || decimal.Round(dto.CustoUnitario, 2) != dto.CustoUnitario ||
            dto.CustoUnitario * dto.Quantidade > 9999999999.99m ||
            dto.Data == default || dto.Data > hoje)
            return BadRequest(new { mensagem = "Confirme a compra e revise produto, quantidade, custo unitário e data." });

        var horario = dto.Data.ToDateTime(new TimeOnly(12, 0));
        var resultado = await estoque.RegistrarEntradaAsync(new RegistrarEntradaDto
        {
            IdSincronizacao = dto.IdSincronizacao,
            ProdutoId = dto.ProdutoId,
            Quantidade = dto.Quantidade,
            CustoUnitario = dto.CustoUnitario,
            DataMovimentacao = new DateTimeOffset(horario, Fuso.GetUtcOffset(horario))
        }, usuario);
        if (resultado.Erro is not null)
            return BadRequest(new { mensagem = resultado.Erro });
        if (resultado.Movimentacao is not { } compra)
            return StatusCode(503, new { mensagem = "Não foi possível confirmar a compra." });
        return Ok(Comprovante(compra, resultado.JaExistia));
    }

    [HttpGet("confirmacoes/{id:guid}")]
    public async Task<IActionResult> Recuperar(Guid id)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        var usuario = Usuario();
        if (string.IsNullOrWhiteSpace(usuario)) return Unauthorized();
        if (id == Guid.Empty) return BadRequest();
        var compra = await estoque.RecuperarAssistenteAsync(id, usuario);
        if (compra is null)
            return NotFound(new { mensagem = "Confirmação não encontrada. Isso não comprova que a operação falhou." });
        return Ok(Comprovante(compra, true));
    }

    private static object Comprovante(MovimentacaoEstoqueDto compra, bool existente) => new
    {
        idSincronizacao = compra.IdSincronizacao,
        compraId = compra.Id, despesaId = compra.DespesaId,
        situacao = existente ? "ja_registrada" : "registrada",
        finalizado = true,
        compra
    };

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class ConfirmarCompraDto
    {
        public Guid IdSincronizacao { get; set; }
        public bool Confirmado { get; set; }
        [Range(1, int.MaxValue)] public int ProdutoId { get; set; }
        [Range(1, int.MaxValue)] public int Quantidade { get; set; }
        public decimal CustoUnitario { get; set; }
        public DateOnly Data { get; set; }
    }
}
