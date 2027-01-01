using Microsoft.Extensions.Options;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using SimonAguas.API.Dados;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SimonAguas.API.DTOs.Assistente;
using Microsoft.Extensions.Logging;
using SimonAguas.API.Servicos.Assistente;

namespace SimonAguas.API.Controllers;

[ApiController]
[Authorize]
[ValidateAntiForgeryToken]
[Route("api/assistente/contexto")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("assistente")]
public sealed class AssistenteContextualController(
    IWebHostEnvironment ambiente,
    PreviaHttpAssistenteServico previas,
    IServicoInteligenciaArtificial inteligencia,
    ILogger<AssistenteContextualController> log,
    SimonAguasContexto? banco = null,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null) : ControllerBase
{
    [HttpPost("previas")]
    [Consumes("application/json")]
    [RequestSizeLimit(131072)]
    public IActionResult Preparar(PrepararContextoDto dto)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        var usuario = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(usuario))
            return Unauthorized();

        try
        {
            // Usa apenas nomes ativos no servidor; nunca envia a lista ao provedor.
            var nomes = banco?.Clientes.Where(c => c.Ativo).Select(c => c.Nome).ToList();
            var previa = ConversaContextualAssistenteServico.Preparar(dto.Texto, dto.Historico, dto.Imagem, nomes);
            if (!dto.Imagem && ConversaContextualAssistenteServico.ResponderLocal(dto.Texto) is string resposta)
                return Ok(new { tipo = "conversa", resposta, local = true, somenteRevisao = true });
            var criada = previas.CriarContextual(usuario, previa);
            if (criada is null)
                return StatusCode(429, new { mensagem = "Há muitas prévias abertas. Descarte uma ou aguarde a expiração." });

            return Ok(new
            {
                tipo = "previa", previaId = criada.Value.Id, expiraEm = criada.Value.ExpiraEm,
                textoParaEnviar = previa.TextoParaEnviar, dadosLocais = previa.DadosLocais,
                precisaAutorizar = true, somenteRevisao = true
            });
        }
        catch (InvalidDataException ex)
        {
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
    public async Task<IActionResult> Interpretar(Guid id, AutorizarContextoDto dto, CancellationToken token)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        var usuario = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(usuario))
            return Unauthorized();
        if (!dto.Autorizado)
            return BadRequest(new { mensagem = "Confirme o envio do texto protegido antes de continuar." });

        var previa = previas.ConsumirContextual(usuario, id);
        if (previa is null)
            return NotFound(new { mensagem = "Prévia não encontrada, expirada ou já utilizada." });

        try
        {
            var resultado = await new ConversaContextualAssistenteServico(inteligencia).InterpretarAsync(previa, token);
            token.ThrowIfCancellationRequested();
            if (resultado.Tipo == "administracao" && resultado.Administracao is not null)
                return Ok(new { tipo = "administracao", resposta = resultado.Resposta,
                    administracao = resultado.Administracao, somenteRevisao = true });
            if (resultado.Tipo == "entrega" && resultado.Entrega is not null)
                return Ok(new { tipo = "entrega", resposta = resultado.Resposta,
                    entrega = resultado.Entrega, somenteRevisao = true });
            if (resultado.Tipo == "compra" && resultado.Compra is not null)
                return Ok(new { tipo = "compra", resposta = resultado.Resposta,
                    compra = resultado.Compra, somenteRevisao = true });
            if (resultado.Tipo == "despesa" && resultado.Despesa is not null)
                return Ok(new { tipo = "despesa", resposta = resultado.Resposta,
                    despesa = resultado.Despesa, somenteRevisao = true });
            if (resultado.Tipo == "consulta" && resultado.Consulta is not null)
                return Ok(new { tipo = "consulta", consulta = resultado.Consulta, somenteRevisao = true });
            if ((resultado.Tipo is "quitacao" or "devolucao") && resultado.Pedido is not null)
                return Ok(new { tipo = resultado.Tipo, resposta = resultado.Resposta,
                    pedido = resultado.Pedido, somenteRevisao = true });
            if (resultado.Tipo != "pedido" || resultado.Pedido is null)
                return Ok(new { tipo = resultado.Tipo, resposta = resultado.Resposta, somenteRevisao = true });

            var sessao = previas.Rascunhos.GuardarInterpretacao(usuario, resultado.Pedido,
                resultado.VaziosDeclarados, resultado.EmprestimoPrevisto);
            if (sessao is null)
                return StatusCode(429, new { mensagem = "Não foi possível abrir outra revisão." });
            return Ok(new
            {
                tipo = "pedido", resposta = resultado.Resposta, pedido = resultado.Pedido,
                interpretacaoId = sessao.Id, expiraEm = sessao.ExpiraEm,
                vaziosDeclarados = resultado.VaziosDeclarados, emprestimoPrevisto = resultado.EmprestimoPrevisto,
                somenteRevisao = true
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            // Não registra prompt, resposta, dados de clientes, mensagens de exceção
            // ou chave do provedor. Apenas categoria e código HTTP, se disponível.
            var (codigo, mensagem) = ex switch
            {
                HttpRequestException { StatusCode: System.Net.HttpStatusCode.TooManyRequests } =>
                    ("gemini_limite", "O Gemini atingiu um limite próprio. Aguarde antes de tentar novamente."),
                HttpRequestException => ("gemini_http", "Falha de comunicação com o Gemini. Tente mais tarde."),
                TimeoutException => ("gemini_tempo", "O Gemini demorou demais para responder."),
                System.Text.Json.JsonException => ("resposta_json", "O Gemini retornou uma resposta em formato inesperado."),
                InvalidDataException { Message: "Tipo de resposta inválido." } =>
                    ("resposta_tipo", "O Gemini não identificou o tipo da resposta (conversa, consulta, pedido, quitação, devolução, despesa, compra ou esclarecimento)."),
                InvalidDataException { Message: "Resposta vazia ou acima do limite." } =>
                    ("resposta_tamanho", "O Gemini retornou uma resposta vazia ou acima do limite."),
                InvalidDataException { Message: "Resposta de conversa inválida." } =>
                    ("resposta_texto", "O Gemini não retornou um texto de conversa válido."),
                InvalidDataException { Message: "A raiz da resposta não é um objeto." } =>
                    ("resposta_raiz", "O Gemini retornou uma estrutura de resposta inesperada."),
                InvalidDataException { Message: "Chaves duplicadas na resposta." } =>
                    ("resposta_duplicada", "O Gemini retornou informações contraditórias no formato da resposta."),
                InvalidDataException => ("resposta_invalida", "A resposta do Gemini não passou pela validação."),
                InvalidOperationException => ("estado_indisponivel", "Não foi possível obter ou preparar a resposta do assistente."),
                _ => ("falha_interna", "Não foi possível concluir a conversa.")
            };
            log.LogWarning("Interpretação contextual: {Codigo}, tipo {Tipo}, HTTP {Status}",
                codigo, ex.GetType().Name, (ex as HttpRequestException)?.StatusCode);
            return StatusCode(503, new { codigo, mensagem = mensagem + " Crie outra prévia se desejar tentar novamente." });
        }
    }

    // Edição humana de uma interpretação ainda na versão zero. Não usa Gemini,
    // não consulta cadastros nem registra vendas/pagamentos. A revisão comercial
    // oficial continua obrigatória antes de qualquer operação persistente.
    [HttpPost("pedidos/{id:guid}/revisar")]
    [Consumes("application/json")]
    [RequestSizeLimit(16384)]
    public IActionResult RevisarPedido(Guid id, EditarPedidoContextoDto dto)
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente)) return NotFound();
        var usuario = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(usuario))
            return Unauthorized();
        var anterior = previas.Rascunhos.Obter(usuario, id);
        if (anterior is null) return NotFound(new { mensagem = "Revisão não encontrada ou expirada." });
        if (anterior.Versao != 0)
            return Conflict(new { mensagem = "Esta interpretação já avançou para outra revisão." });

        if (dto.Itens is null || dto.Itens.Count is < 1 or > 10 ||
            dto.Itens.Any(i => i is null || i.Quantidade is <= 0 or > 100 ||
                (i.TipoVenda is not (null or "troca" or "garrafao_completo"))) ||
            dto.ModalidadeRecebimento is not (null or "entrega" or "retirada") ||
            dto.FormaPagamento is not (null or "pix" or "dinheiro" or "fiado") ||
            dto.SituacaoPagamento is not (null or "nao_informado" or "prometido" or "declarado_realizado") ||
            dto.VaziosDeclarados is < 0 or > 1000)
            return BadRequest(new { mensagem = "Revise as opções e quantidades informadas." });

        var pedido = new ValidadorPedidoServico().Validar(new InterpretacaoPedidoDto
        {
            Intencao = "registrar_venda",
            Cliente = dto.Cliente, Telefone = dto.Telefone, Endereco = dto.Endereco,
            ModalidadeRecebimento = dto.ModalidadeRecebimento,
            FormaPagamento = dto.FormaPagamento, SituacaoPagamento = dto.SituacaoPagamento,
            PrevisaoPagamento = dto.PrevisaoPagamento,
            Itens = dto.Itens.Select(i => new ItemPedidoDto
            {
                Produto = i.Produto, Quantidade = i.Quantidade, TipoVenda = i.TipoVenda
            }).ToList()
        });

        var unico = pedido.Itens.Count == 1 && pedido.Itens[0].TipoVenda == "troca" &&
            pedido.Itens[0].Quantidade.HasValue;
        int? vazios = unico ? dto.VaziosDeclarados : null;
        if (unico && vazios > pedido.Itens[0].Quantidade)
            return BadRequest(new { mensagem = "Vazios declarados não podem exceder a quantidade de troca." });
        int? emprestimo = vazios.HasValue ? pedido.Itens[0].Quantidade - vazios : null;
        if (vazios.HasValue)
            pedido.Observacoes = $"Vazios declarados para esta venda: {vazios.Value}. Confirmar recebimento físico.";

        // Primeiro cria a nova interpretação; só a entrega se puder descartar a
        // anterior na versão original. Um conflito não duplica revisões válidas.
        var nova = previas.Rascunhos.GuardarInterpretacao(usuario, pedido, vazios, emprestimo);
        if (nova is null)
            return StatusCode(429, new { mensagem = "Há muitas revisões abertas. Aguarde a expiração de outra revisão." });
        if (previas.Rascunhos.Descartar(usuario, id, 0) != ResultadoAlteracaoRascunho.Ok)
        {
            previas.Rascunhos.Descartar(usuario, nova.Id, 0);
            return Conflict(new { mensagem = "A revisão original mudou. Nenhuma edição foi aplicada." });
        }
        return Ok(new
        {
            tipo = "pedido", pedido, interpretacaoId = nova.Id, expiraEm = nova.ExpiraEm,
            vaziosDeclarados = vazios, emprestimoPrevisto = emprestimo,
            resposta = "Dados atualizados. Confira o formulário.",
            somenteRevisao = true
        });
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class EditarPedidoContextoDto
    {
        [MaxLength(100)] public string? Cliente { get; set; }
        [MaxLength(20)] public string? Telefone { get; set; }
        [MaxLength(250)] public string? Endereco { get; set; }
        public string? ModalidadeRecebimento { get; set; }
        public string? FormaPagamento { get; set; }
        public string? SituacaoPagamento { get; set; }
        [MaxLength(80)] public string? PrevisaoPagamento { get; set; }
        public int? VaziosDeclarados { get; set; }
        [Required] public List<ItemEditadoDto> Itens { get; set; } = [];
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class ItemEditadoDto
    {
        [MaxLength(150)] public string? Produto { get; set; }
        public int? Quantidade { get; set; }
        public string? TipoVenda { get; set; }
    }

    // O DELETE existente em api/assistente/previas/{id} descarta ambos os modos.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class PrepararContextoDto
    {
        [Required, MaxLength(14000)] public string Texto { get; set; } = "";
        public List<string>? Historico { get; set; }
        public bool Imagem { get; set; }
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class AutorizarContextoDto
    {
        public bool Autorizado { get; set; }
    }
}
