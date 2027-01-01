using Microsoft.Extensions.Options;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SimonAguas.API.Servicos.Assistente;

namespace SimonAguas.API.Controllers;

// Assistente: a interpretação cria apenas uma revisão; não registra vendas.
[ApiController]
[Authorize]
[ValidateAntiForgeryToken]
[Route("api/assistente")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("assistente")]
public sealed class AssistenteController(
    IWebHostEnvironment ambiente,
    PreviaHttpAssistenteServico previas,
    InterpretacaoPedidoServico interpretador,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null) : ControllerBase
{
    [HttpPost("previas")]
    [Consumes("application/json")]
    [RequestSizeLimit(65536)]
    public IActionResult Preparar(PrepararPreviaDto dto)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        var usuario = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(usuario))
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(dto.Texto) || dto.Texto.Length > 4000)
            return BadRequest(new { mensagem = "Informe um texto de até 4000 caracteres." });

        try
        {
            // O servidor reconstrói os campos permitidos; não aceita texto
            // supostamente protegido, preço ou autorização enviados pelo frontend.
            var protecao = new ProtecaoDadosAssistente().Proteger(dto.Texto);
            var previa = new PreparacaoComercialOcrAssistente().Preparar(protecao);
            var criada = previas.Criar(usuario, previa);
            if (criada is null)
                return StatusCode(StatusCodes.Status429TooManyRequests,
                    new { mensagem = "Há muitas prévias abertas. Descarte uma ou aguarde a expiração." });

            return Ok(new
            {
                previaId = criada.Value.Id,
                expiraEm = criada.Value.ExpiraEm,
                previa,
                precisaAutorizar = true,
                somenteRevisao = true
            });
        }
        catch (InvalidDataException ex)
        {
            // As mensagens deste preparador são fixas ou usam número de linha.
            return UnprocessableEntity(new { mensagem = ex.Message });
        }
        catch (ArgumentException)
        {
            return BadRequest(new { mensagem = "Texto inválido." });
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return UnprocessableEntity(new { mensagem = "Não foi possível proteger o texto dentro do limite." });
        }
    }

    [HttpPost("previas/{id:guid}/interpretar")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    public async Task<IActionResult> Interpretar(Guid id, AutorizarPreviaDto dto,
        CancellationToken cancellationToken)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        var usuario = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(usuario))
            return Unauthorized();
        if (!dto.Autorizado)
            return BadRequest(new { mensagem = "Confirme expressamente o envio da prévia comercial." });

        var previa = previas.Consumir(usuario, id);
        if (previa is null)
            return NotFound(new { mensagem = "Prévia não encontrada, expirada ou já utilizada." });

        try
        {
            var pedido = await new InterpretacaoOcrAssistenteServico(interpretador)
                .InterpretarAsync(previa, true, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (pedido.Intencao != "registrar_venda" || pedido.PossuiAmbiguidade ||
                (pedido.Alternativas?.Count ?? 0) != 0)
                return UnprocessableEntity(new { mensagem = "Esclareça o pedido antes de abrir a revisão." });
            var sessao = previas.Rascunhos.GuardarInterpretacao(usuario, pedido,
                previa.VaziosDeclarados, previa.EmprestimoPrevisto);
            if (sessao is null)
                return StatusCode(StatusCodes.Status429TooManyRequests, new
                {
                    mensagem = "Não foi possível abrir outra revisão. Descarte rascunhos antigos ou aguarde a expiração. A prévia já foi consumida."
                });
            return Ok(new
            {
                pedido,
                interpretacaoId = sessao.Id,
                expiraEm = sessao.ExpiraEm,
                vaziosDeclarados = previa.VaziosDeclarados,
                emprestimoPrevisto = previa.EmprestimoPrevisto,
                somenteRevisao = true
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Não devolver corpo HTTP do provedor, chaves ou dados pessoais.
            // A prévia foi consumida; não iniciar outra chamada automaticamente.
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { mensagem = "Não foi possível concluir a interpretação. Crie uma nova prévia se desejar tentar novamente." });
        }
    }

    [HttpDelete("previas/{id:guid}")]
    public IActionResult Descartar(Guid id)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        var usuario = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(usuario))
            return Unauthorized();
        return previas.Descartar(usuario, id) ? NoContent() : NotFound();
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class PrepararPreviaDto
    {
        [Required, MaxLength(4000)]
        public string Texto { get; set; } = "";
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class AutorizarPreviaDto
    {
        public bool Autorizado { get; set; }
    }
}
