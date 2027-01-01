using SimonAguas.API.Servicos.Assistente;
using Microsoft.Extensions.Options;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SimonAguas.API.DTOs.Despesas;
using SimonAguas.API.Servicos;

namespace SimonAguas.API.Controllers;

[ApiController]
[Authorize]
[ValidateAntiForgeryToken]
[Route("api/assistente/despesas")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("assistente")]
public sealed class AssistenteDespesasController(
    IWebHostEnvironment ambiente, DespesaServico despesas,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null) : ControllerBase
{
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Fortaleza");

    private string? Usuario() => User.Identity?.IsAuthenticated == true
        ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;

    [HttpPost("registrar")]
    [Consumes("application/json")]
    [RequestSizeLimit(8192)]
    public async Task<IActionResult> Registrar(ConfirmarDespesaDto dto)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        var usuario = Usuario();
        if (string.IsNullOrWhiteSpace(usuario)) return Unauthorized();
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Fuso));
        if (!dto.Confirmado || dto.IdSincronizacao == Guid.Empty ||
            dto.CategoriaDespesaId <= 0 || dto.Valor <= 0 ||
            dto.Valor > 9999999999.99m || decimal.Round(dto.Valor, 2) != dto.Valor ||
            dto.Data == default || dto.Data > hoje || dto.Descricao?.Length > 200)
            return BadRequest(new { mensagem = "Confirme a despesa e revise categoria, valor e data." });

        var horario = dto.Data.ToDateTime(new TimeOnly(12, 0));
        var resultado = await despesas.RegistrarAsync(new CriarDespesaDto
        {
            IdSincronizacao = dto.IdSincronizacao,
            CategoriaDespesaId = dto.CategoriaDespesaId,
            Valor = dto.Valor,
            Descricao = string.IsNullOrWhiteSpace(dto.Descricao) ? null : dto.Descricao.Trim(),
            DataDespesa = new DateTimeOffset(horario, Fuso.GetUtcOffset(horario))
        }, usuario);
        if (resultado.Erro is not null)
            return BadRequest(new { mensagem = resultado.Erro });
        if (resultado.Despesa is not { } despesa)
            return StatusCode(503, new { mensagem = "Não foi possível confirmar a despesa." });
        return Ok(Comprovante(despesa, resultado.JaExistia));
    }

    [HttpGet("confirmacoes/{id:guid}")]
    public async Task<IActionResult> Recuperar(Guid id)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        var usuario = Usuario();
        if (string.IsNullOrWhiteSpace(usuario)) return Unauthorized();
        if (id == Guid.Empty) return BadRequest();
        var despesa = await despesas.RecuperarAssistenteAsync(id, usuario);
        if (despesa is null)
            return NotFound(new { mensagem = "Confirmação não encontrada. Isso não comprova que a operação falhou." });
        return Ok(Comprovante(despesa, true));
    }

    private static object Comprovante(DespesaDto despesa, bool existente) => new
    {
        idSincronizacao = despesa.IdSincronizacao,
        despesaId = despesa.Id,
        situacao = existente ? "ja_registrada" : "registrada",
        finalizado = true,
        despesa
    };

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class ConfirmarDespesaDto
    {
        public Guid IdSincronizacao { get; set; }
        public bool Confirmado { get; set; }
        [Range(1, int.MaxValue)] public int CategoriaDespesaId { get; set; }
        [MaxLength(200)] public string? Descricao { get; set; }
        public decimal Valor { get; set; }
        public DateOnly Data { get; set; }
    }
}
