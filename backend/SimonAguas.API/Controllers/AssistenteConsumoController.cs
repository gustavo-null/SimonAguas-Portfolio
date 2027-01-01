using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using SimonAguas.API.Servicos.Assistente;

namespace SimonAguas.API.Controllers;

// Consulta autenticada, somente leitura. Não chama Gemini, não reserva cota,
// não devolve chaves, configuração completa ou dados comerciais.
[ApiController]
[Authorize]
[Route("api/assistente/consumo")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("assistente")]
public sealed class AssistenteConsumoController(
    IWebHostEnvironment ambiente,
    ControladorConsumoGemini consumo,
    IOptions<ConfiguracaoGemini> configuracao,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null) : ControllerBase
{
    [HttpGet]
    public IActionResult Consultar()
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        if (User.Identity?.IsAuthenticated != true ||
            string.IsNullOrWhiteSpace(User.FindFirstValue(ClaimTypes.NameIdentifier)))
            return Unauthorized();

        try
        {
            var estado = consumo.ConsultarConsumo();
            return Ok(new ConsumoAssistenteDto(
                estado.RequisicoesHoje,
                estado.RequisicoesRestantesHoje,
                configuracao.Value.LimiteRequisicoesPorDia,
                estado.RequisicoesUltimoMinuto,
                estado.RequisicoesRestantesMinuto,
                configuracao.Value.LimiteRequisicoesPorMinuto));
        }
        catch (Exception)
        {
            // Banco/configuração indisponíveis: não inventar saldo nem expor detalhes.
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { mensagem = "Consumo do assistente indisponível." });
        }
    }

    public sealed record ConsumoAssistenteDto(
        int RequisicoesHoje,
        int RequisicoesRestantesHoje,
        int LimiteRequisicoesPorDia,
        int RequisicoesUltimoMinuto,
        int RequisicoesRestantesMinuto,
        int LimiteRequisicoesPorMinuto);
}
