using Microsoft.Extensions.Options;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SimonAguas.API.Servicos.Assistente;

namespace SimonAguas.API.Controllers;

// Assistente: recebe somente o corpo binário da imagem, não multipart.
// Assim não há arquivo de upload gerenciado pelo model binding.
// As validações de formato real, dimensões e decodificação pertencem
// ao ValidadorImagemAssistente, não ao Content-Type informado pelo cliente.
[ApiController]
[Authorize]
[Route("api/assistente/imagens")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("assistente-ocr")]
public sealed class AssistenteImagensController(
    IWebHostEnvironment ambiente, IExtracaoOcrAssistente extracao,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null) : ControllerBase
{
    // Não acumular uploads aguardando o Tesseract. A proteção do serviço OCR
    // continua existindo para outras entradas, como o console.
    private static readonly SemaphoreSlim ControleHttp = new(1, 1);
    private static readonly HashSet<string> TiposAceitos = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/octet-stream", "image/jpeg", "image/png", "image/webp"
    };

    [HttpPost("extrair")]
    [ValidateAntiForgeryToken]
    [Consumes("application/octet-stream", "image/jpeg", "image/png", "image/webp")]
    [RequestSizeLimit(ValidadorImagemAssistente.MaximoBytes)]
    public async Task<IActionResult> Extrair(CancellationToken cancellationToken)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        if (User.Identity?.IsAuthenticated != true ||
            string.IsNullOrWhiteSpace(User.FindFirstValue(ClaimTypes.NameIdentifier)))
            return Unauthorized();

        var tipo = Request.ContentType?.Split(';', 2)[0].Trim();
        if (tipo is null || !TiposAceitos.Contains(tipo))
            return StatusCode(StatusCodes.Status415UnsupportedMediaType,
                new { mensagem = "Envie o corpo binário de uma imagem PNG, JPEG ou WebP." });

        if (Request.ContentLength is <= 0)
            return BadRequest(new { mensagem = "Imagem vazia." });

        if (Request.ContentLength > ValidadorImagemAssistente.MaximoBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge,
                new { mensagem = "Limite de 5 MB por imagem." });

        cancellationToken.ThrowIfCancellationRequested();
        if (!ControleHttp.Wait(0))
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { mensagem = "Já existe uma extração em andamento. Tente novamente depois." });

        try
        {
            // O serviço lê no máximo 5 MB + 1 byte e impõe prazo de processamento.
            // A imagem não é reenviada, nem persistida pela aplicação.
            var resultado = await extracao.ExtrairAsync(Request.Body, cancellationToken);
            var textoLimpo = new LimpezaTextoOcrAssistente().Limpar(resultado.Texto);
            if (string.IsNullOrWhiteSpace(textoLimpo))
                return UnprocessableEntity(new { mensagem = "Nenhum texto útil foi identificado. Confira a imagem." });

            var protecao = new ProtecaoDadosAssistente().Proteger(textoLimpo);

            return Ok(new
            {
                imagem = new
                {
                    formato = resultado.Imagem.Formato,
                    largura = resultado.Imagem.Largura,
                    altura = resultado.Imagem.Altura
                },
                textoOriginal = resultado.Texto,
                textoLimpo,
                textoProtegido = protecao.TextoProtegido,
                dadosIdentificados = protecao.DadosProtegidos
                    .Select(d => new { identificador = d.Identificador, tipo = d.Tipo }).ToArray(),
                requerRevisao = true,
                envioAutorizado = false,
                requisicoesGemini = 0
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Microsoft.AspNetCore.Http.BadHttpRequestException ex)
        {
            // O Kestrel pode rejeitar um corpo acima do limite durante a leitura.
            return StatusCode(ex.StatusCode == StatusCodes.Status413PayloadTooLarge
                ? StatusCodes.Status413PayloadTooLarge : StatusCodes.Status400BadRequest,
                new { mensagem = "Corpo da requisição inválido ou acima do limite." });
        }
        catch (InvalidDataException)
        {
            return UnprocessableEntity(new { mensagem = "Imagem ou texto inválido. Confira formato, tamanho, dimensões e legibilidade." });
        }
        catch (TimeoutException)
        {
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                new { mensagem = "O processamento da imagem excedeu o tempo limite." });
        }
        catch (OperationCanceledException)
        {
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                new { mensagem = "O processamento da imagem excedeu o tempo limite." });
        }
        catch (Exception)
        {
            // Não revelar saída do Tesseract, caminhos, dados pessoais ou exceções internas.
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { mensagem = "Não foi possível processar a imagem no servidor." });
        }
        finally
        {
            ControleHttp.Release();
        }
    }
}
