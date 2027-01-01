using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;

namespace SimonAguas.API.Controllers;

[ApiController]
[Authorize]
[Route("api/assistente/vendas/confirmacoes")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("assistente")]
public sealed class AssistenteRecuperacaoVendaController(
    IWebHostEnvironment ambiente,
    RecuperacaoVendaAssistenteServico recuperacao,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null) : ControllerBase
{
    [HttpGet("{idSincronizacao:guid}")]
    public async Task<IActionResult> Recuperar(
        Guid idSincronizacao, CancellationToken token)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        if (idSincronizacao == Guid.Empty) return BadRequest();

        try
        {
            var resultado = await recuperacao.RecuperarAsync(idSincronizacao, token);
            if (!resultado.Autorizado) return StatusCode(403);
            if (resultado.Venda is not { } venda)
                return NotFound(new { mensagem = "Confirmação não encontrada. Isso não comprova que a operação falhou." });

            return Ok(new
            {
                rascunhoId = idSincronizacao,
                vendaId = venda.Id,
                idSincronizacao = venda.IdSincronizacao,
                situacao = "ja_registrada",
                mensagem = "Venda existente recuperada.",
                venda = VendaServico.ConverterParaDto(venda),
                finalizado = true,
                podeRegistrar = false
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return StatusCode(503, new { mensagem = "Não foi possível consultar a confirmação. Não repita a venda sem verificar." });
        }
    }
}
