using Microsoft.Extensions.Options;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;

namespace SimonAguas.API.Controllers;

[ApiController]
[Authorize]
[AutoValidateAntiforgeryToken]
[Route("api/assistente")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("assistente")]
[RequestSizeLimit(65536)]
public sealed class AssistenteRascunhosController(
    IWebHostEnvironment ambiente,
    PreviaHttpAssistenteServico armazenamento,
    ConsultaClienteAssistenteServico clientes,
    PreparacaoItensAssistenteServico preparacao,
    MontagemRascunhoVendaServico montagem,
    CadastroClienteAssistenteServico cadastro,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null) : ControllerBase
{
    private RascunhosHttpAssistenteServico Sessoes =>
        armazenamento.Rascunhos;

    private string Usuario =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    // =====================================================
    // CATÁLOGO
    // =====================================================

    [HttpGet("catalogo")]
    public Task<IActionResult> Catalogo(CancellationToken token) =>
        Executar(async () =>
        {
            if (AcessoInvalido() is { } erro)
                return erro;

            return Ok(await montagem.CatalogoAsync(token));
        }, token);

    // =====================================================
    // ABERTURA E CONSULTA DE RASCUNHOS
    // =====================================================

    [HttpPost("rascunhos")]
    [Consumes("application/json")]
    public Task<IActionResult> Abrir(
        AbrirRascunhoHttpDto dto,
        CancellationToken token) => Executar(async () =>
    {
        if (AcessoInvalido() is { } erro)
            return erro;

        var sessao = Sessoes.Obter(Usuario, dto.InterpretacaoId);

        if (sessao is null)
            return Ausente();

        if (sessao.Rascunho is not null)
            return Conflito();

        var busca = await clientes.BuscarAsync(
            sessao.Pedido, token);

        var itens = await preparacao.PrepararAsync(
            sessao.Pedido, null, token);

        var rascunho = MontagemRascunhoVendaServico.Criar(
            sessao.Pedido, null, itens);

        return await SalvarAsync(sessao with
        {
            Rascunho = rascunho,
            Busca = busca,
            Sugestoes = itens
        }, token);

    }, token);

    [HttpGet("rascunhos/{id:guid}")]
    public Task<IActionResult> Obter(
        Guid id,
        CancellationToken token) => Executar(async () =>
    {
        if (Carregar(id, null, out var sessao) is { } erro)
            return erro;

        var revisao = await montagem.RevisarAsync(
            sessao!.Rascunho!, token);

        return Resposta(sessao, revisao);

    }, token);

    // =====================================================
    // BUSCA E CONFIRMAÇÃO DE CLIENTES
    // =====================================================

    [HttpPost("clientes/buscar")]
    [Consumes("application/json")]
    public Task<IActionResult> BuscarCliente(
        BuscarClienteHttpDto dto,
        CancellationToken token) => Executar(async () =>
    {
        if (Carregar(
            dto.RascunhoId,
            dto.Versao,
            out var sessao) is { } erro)
        {
            return erro;
        }

        var busca = await clientes.BuscarAsync(
            dto.Nome, dto.Telefone, token);

        // Uma nova busca invalida o vínculo e as
        // confirmações comerciais anteriores.
        var itens = await preparacao.PrepararAsync(
            sessao!.Pedido, null, token);

        var rascunho = MontagemRascunhoVendaServico.Criar(
            sessao.Pedido, null, itens);

        return await SalvarAsync(sessao with
        {
            Busca = busca,
            Rascunho = rascunho,
            Sugestoes = itens,
            CadastroProposto = null
        }, token);

    }, token);

    [HttpPost("clientes/confirmar")]
    [Consumes("application/json")]
    public Task<IActionResult> ConfirmarCliente(
        ConfirmarClienteHttpDto dto,
        CancellationToken token) => Executar(async () =>
    {
        if (Carregar(
            dto.RascunhoId,
            dto.Versao,
            out var sessao) is { } erro)
        {
            return erro;
        }

        if (!dto.Confirmado || sessao!.Busca is null)
        {
            return BadRequest(new
            {
                mensagem = "Confirme expressamente um cliente da busca atual."
            });
        }

        var confirmacao = await clientes.ConfirmarAsync(
            sessao.Busca,
            dto.ClienteId,
            true,
            token);

        if (confirmacao.Cliente is null)
        {
            return UnprocessableEntity(new
            {
                mensagem = confirmacao.Mensagem,
                situacao = confirmacao.Situacao
            });
        }

        var itens = await preparacao.PrepararAsync(
            sessao.Pedido,
            confirmacao.Cliente,
            token);

        var rascunho = MontagemRascunhoVendaServico.Criar(
            sessao.Pedido,
            confirmacao.Cliente,
            itens);

        return await SalvarAsync(sessao with
        {
            Rascunho = rascunho,
            Sugestoes = itens,
            CadastroProposto = null
        }, token);

    }, token);

    // =====================================================
    // REVISÃO DE NOVO CADASTRO
    // =====================================================

    [HttpPost("clientes/revisar-cadastro")]
    [Consumes("application/json")]
    public Task<IActionResult> RevisarCadastro(
        RevisarCadastroHttpDto dto,
        CancellationToken token) => Executar(async () =>
    {
        if (Carregar(
            dto.RascunhoId,
            dto.Versao,
            out var sessao) is { } erro)
        {
            return erro;
        }

        if (sessao!.Rascunho!.Cliente is not null)
        {
            return BadRequest(new
            {
                mensagem = "Desvincule o cliente com uma nova busca antes de revisar um novo cadastro."
            });
        }

        var proposta = await cadastro.RevisarAsync(
            new RascunhoClienteAssistenteDto(
                dto.Nome,
                dto.Telefone,
                dto.Endereco,
                dto.PontoReferencia,
                dto.Entrega),
            token);

        return await SalvarAsync(sessao with
        {
            CadastroProposto = proposta,
            Busca = proposta.Busca
        }, token);

    }, token);

    // =====================================================
    // CADASTRO DEFINITIVO DE CLIENTES
    // =====================================================

    [HttpPost("clientes/cadastrar")]
    [Consumes("application/json")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> CadastrarCliente(
        CadastrarClienteHttpDto dto,
        [FromServices] RegistroClienteAssistenteServico registro,
        CancellationToken token) => Executar(async () =>
    {
        if (AcessoInvalido() is { } erro)
            return erro;

        if (!dto.Confirmado || dto.Versao < 0)
        {
            return BadRequest(new
            {
                mensagem = "Confirme expressamente a revisão atual."
            });
        }

        var reserva = Sessoes.ReservarCadastro(
            Usuario,
            dto.RascunhoId,
            dto.Versao,
            out var sessao);

        if (reserva == ResultadoAlteracaoRascunho.Ausente)
            return Ausente();

        if (reserva != ResultadoAlteracaoRascunho.Ok)
            return Conflito();

        try
        {
            if (sessao!.Rascunho is null ||
                sessao.Rascunho.Cliente is not null ||
                sessao.CadastroProposto is not
                    { RevisaoCompleta: true } proposta ||
                sessao.Sugestoes is null)
            {
                return BadRequest(new
                {
                    mensagem = "Revise um novo cadastro antes de confirmar."
                });
            }

            var resultado = await registro.RegistrarAsync(
                proposta,
                sessao.Id,
                true,
                token);

            if (resultado.Cliente is null)
            {
                return UnprocessableEntity(new
                {
                    mensagem = resultado.Mensagem,
                    situacao = resultado.Situacao
                });
            }

            // Após o commit, vincular sem depender
            // do cancelamento da requisição HTTP.
            var rascunho = MontagemRascunhoVendaServico.Criar(
                sessao.Pedido,
                resultado.Cliente,
                sessao.Sugestoes);

            var atual = Sessoes.ConcluirCadastro(
                Usuario,
                sessao with { Rascunho = rascunho });

            return Ok(new
            {
                rascunhoId = atual.Id,
                versao = atual.Versao,
                cliente = resultado.Cliente,
                situacao = resultado.Situacao,
                rascunho = atual.Rascunho,
                podeRegistrar = false
            });
        }
        finally
        {
            Sessoes.LiberarCadastro(dto.RascunhoId);
        }

    }, token);

    // =====================================================
    // EDIÇÃO DO RASCUNHO DE VENDA
    // =====================================================

    [HttpPut("rascunhos/{id:guid}")]
    [Consumes("application/json")]
    public Task<IActionResult> Editar(
        Guid id,
        EditarRascunhoHttpDto dto,
        CancellationToken token) => Executar(async () =>
    {
        if (Carregar(id, dto.Versao, out var sessao) is { } erro)
            return erro;

        if (!DadosEdicaoValidos(dto))
        {
            return BadRequest(new
            {
                mensagem = "Confira quantidades, modalidades, valores, vazios e situação do pagamento."
            });
        }

        var anterior = sessao!.Rascunho!;

        var rascunho = new RascunhoVendaAssistenteDto
        {
            IntencaoValida = anterior.IntencaoValida,
            Cliente = anterior.Cliente,

            Entrega = dto.Entrega,

            RecebimentoConfirmado =
                dto.RecebimentoConfirmado &&
                dto.Entrega.HasValue,

            Endereco = dto.Entrega == true
                ? dto.Endereco?.Trim()
                : null,

            Pagamento = dto.Pagamento,

            ValorRecebidoConfirmado =
                dto.Pagamento is
                    PagamentoRascunho.DinheiroRecebido or
                    PagamentoRascunho.PixRecebido
                ? dto.ValorRecebidoConfirmado
                : null,

            Vencimento =
                dto.Pagamento is
                    PagamentoRascunho.Fiado or
                    PagamentoRascunho.PixPendente
                ? dto.Vencimento
                : null,

            VaziosDevolvidos = dto.VaziosDevolvidos,

            VaziosPorProduto = dto.VaziosPorProduto?
                .Select(v => new VaziosProdutoDto
                {
                    ProdutoId = v!.ProdutoId,
                    Quantidade = v.Quantidade
                })
                .ToList()
        };

        foreach (var item in dto.Itens!)
        {
            rascunho.Itens.Add(new(
                item!.ProdutoId,
                item.Quantidade,
                item.Modalidade,
                item.PrecoNegociado));
        }

        // O preço informado pela interface representa
        // apenas o valor conferido pelo funcionário.
        var revisao = await montagem.RevisarAsync(
            rascunho, token);

        if (revisao.Total.HasValue &&
            revisao.Itens.Count == rascunho.Itens.Count)
        {
            for (int i = 0; i < rascunho.Itens.Count; i++)
            {
                var precoReal = revisao.Itens[i].PrecoUnitario;

                if (precoReal.HasValue &&
                    dto.Itens[i]!.PrecoExibidoConfirmado == precoReal)
                {
                    rascunho.Itens[i] = rascunho.Itens[i] with
                    {
                        PrecoConfirmado = precoReal
                    };
                }
            }
        }

        return await SalvarAsync(sessao with
        {
            Rascunho = rascunho
        }, token);

    }, token);

    // =====================================================
    // REGISTRO DEFINITIVO DE VENDAS
    // =====================================================

    [HttpPost("vendas/registrar")]
    [Consumes("application/json")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RegistrarVenda(
        RegistrarVendaHttpDto dto,
        [FromServices]
        PreparacaoRegistroVendaAssistenteServico preparacaoRegistro,
        [FromServices]
        RegistroVendaAssistenteServico registro,
        CancellationToken token) => Executar(async () =>
    {
        if (AcessoInvalido() is { } erro)
            return erro;

        if (!dto.Confirmado ||
            dto.Versao < 0 ||
            dto.RascunhoId == Guid.Empty)
        {
            return BadRequest(new
            {
                mensagem = "Confirme expressamente a versão atual da venda."
            });
        }

        var usuario = Usuario;

        // Reserva exclusiva durante toda a operação.
        var reserva = Sessoes.ReservarVenda(
            usuario,
            dto.RascunhoId,
            dto.Versao,
            out var sessao);

        if (reserva == ResultadoAlteracaoRascunho.Ausente)
            return Ausente();

        if (reserva != ResultadoAlteracaoRascunho.Ok)
            return Conflito();

        try
        {
            if (sessao?.Rascunho is not { } rascunho ||
                rascunho.Cliente is null ||
                !rascunho.IntencaoValida ||
                sessao.CadastroProposto is not null)
            {
                return BadRequest(new
                {
                    mensagem = "Revise o cliente e os dados da venda antes de confirmar."
                });
            }

            // Recalcula e valida os dados no servidor.
            // O ID do rascunho é a chave de sincronização.
            var preparado = await preparacaoRegistro.PrepararAsync(
                rascunho,
                sessao.Id,
                token);

            if (preparado.Dto is null)
            {
                return UnprocessableEntity(new
                {
                    mensagem = preparado.Erro ??
                        "Existem pendências na revisão da venda."
                });
            }

            token.ThrowIfCancellationRequested();

            // A gravação utiliza o serviço oficial,
            // com autenticação e transação no banco.
            var resultado = await registro.RegistrarAsync(
                preparado.Dto,
                rascunho.Cliente);

            if (resultado.Venda is null)
            {
                return UnprocessableEntity(new
                {
                    mensagem = resultado.Erro ??
                        "Não foi possível registrar a venda."
                });
            }

            // A venda foi persistida.
            // O rascunho não pode ser reutilizado.
            Sessoes.ConcluirVenda(
                usuario,
                sessao.Id,
                sessao.Versao);

            var venda = VendaServico.ConverterParaDto(
                resultado.Venda);

            return Ok(new
            {
                rascunhoId = sessao.Id,
                vendaId = resultado.Venda.Id,
                idSincronizacao = resultado.Venda.IdSincronizacao,

                situacao = resultado.JaExistia
                    ? "ja_registrada"
                    : "registrada",

                mensagem = resultado.JaExistia
                    ? "Esta venda já estava registrada."
                    : "Venda registrada com sucesso.",

                venda,
                finalizado = true,
                podeRegistrar = false
            });
        }
        finally
        {
            Sessoes.LiberarVenda(dto.RascunhoId);
        }

    }, token);

    // =====================================================
    // DESCARTE DO RASCUNHO
    // =====================================================

    [HttpDelete("rascunhos/{id:guid}")]
    public IActionResult Descartar(
        Guid id,
        [FromQuery] long versao = -1)
    {
        if (AcessoInvalido() is { } erro)
            return erro;

        if (versao < 0)
        {
            return BadRequest(new
            {
                mensagem = "Informe a versão atual."
            });
        }

        return Sessoes.Descartar(Usuario, id, versao) switch
        {
            ResultadoAlteracaoRascunho.Ok => NoContent(),
            ResultadoAlteracaoRascunho.Conflito => Conflito(),
            _ => Ausente()
        };
    }

    // =====================================================
    // VALIDAÇÕES INTERNAS
    // =====================================================

    private static bool DadosEdicaoValidos(
        EditarRascunhoHttpDto dto)
    {
        static bool ValorValido(decimal? valor) =>
            valor is null ||
            (valor > 0 &&
             valor <= 9999999999.99m &&
             decimal.Round(valor.Value, 2) == valor);

        if (dto.Versao < 0 ||
            dto.Itens is null ||
            dto.Itens.Count > 50 ||
            dto.Itens.Any(i =>
                i is null ||
                i.ProdutoId is <= 0 ||
                i.Quantidade is <= 0 ||
                (i.Modalidade.HasValue &&
                 !Enum.IsDefined(i.Modalidade.Value)) ||
                !ValorValido(i.PrecoNegociado) ||
                !ValorValido(i.PrecoExibidoConfirmado)) ||
            dto.Itens.Sum(i => (long)(i!.Quantidade ?? 0))
                > int.MaxValue ||
            (dto.Pagamento.HasValue &&
             !Enum.IsDefined(dto.Pagamento.Value)) ||
            !ValorValido(dto.ValorRecebidoConfirmado) ||
            dto.VaziosDevolvidos is < 0 ||
            dto.Endereco?.Length > 250 ||
            dto.Endereco?.Any(char.IsControl) == true ||
            dto.VaziosPorProduto?.Count > 50)
        {
            return false;
        }

        if (dto.VaziosPorProduto is { } vazios &&
            (vazios.Any(v =>
                v is null ||
                v.ProdutoId <= 0 ||
                v.Quantidade < 0) ||
             vazios.Select(v => v!.ProdutoId)
                 .Distinct().Count() != vazios.Count ||
             vazios.Sum(v => (long)v!.Quantidade) > int.MaxValue))
        {
            return false;
        }

        return true;
    }

    private IActionResult? AcessoInvalido()
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente))
            return NotFound();

        if (User.Identity?.IsAuthenticated != true ||
            string.IsNullOrWhiteSpace(Usuario))
        {
            return Unauthorized();
        }

        return null;
    }

    private IActionResult? Carregar(
        Guid id,
        long? versao,
        out SessaoRascunhoHttp? sessao)
    {
        sessao = null;

        if (AcessoInvalido() is { } erro)
            return erro;

        if (versao is < 0)
        {
            return BadRequest(new
            {
                mensagem = "Informe a versão atual."
            });
        }

        sessao = Sessoes.Obter(Usuario, id);

        if (sessao?.Rascunho is null)
            return Ausente();

        if (versao.HasValue &&
            sessao.Versao != versao.Value)
        {
            return Conflito();
        }

        return null;
    }

    private async Task<IActionResult> SalvarAsync(
        SessaoRascunhoHttp sessao,
        CancellationToken token)
    {
        var revisao = await montagem.RevisarAsync(
            sessao.Rascunho!, token);

        token.ThrowIfCancellationRequested();

        var resultado = Sessoes.Atualizar(
            Usuario,
            sessao,
            out var atualizada);

        return resultado switch
        {
            ResultadoAlteracaoRascunho.Ok =>
                Resposta(atualizada!, revisao),

            ResultadoAlteracaoRascunho.Conflito =>
                Conflito(),

            _ => Ausente()
        };
    }

    private IActionResult Resposta(
        SessaoRascunhoHttp sessao,
        RevisaoVendaAssistenteDto revisao) => Ok(new
    {
        rascunhoId = sessao.Id,
        versao = sessao.Versao,
        expiraEm = sessao.ExpiraEm,
        pedido = sessao.Pedido,
        vaziosDeclarados = sessao.VaziosDeclarados,
        emprestimoPrevisto = sessao.EmprestimoPrevisto,
        busca = sessao.Busca,
        sugestoesIniciais = sessao.Sugestoes,
        cadastroProposto = sessao.CadastroProposto,
        rascunho = sessao.Rascunho,
        revisao,
        somenteRevisao = true,
        podeRegistrar = false
    });

    private IActionResult Ausente() => NotFound(new
    {
        mensagem = "Revisão não encontrada, expirada ou descartada."
    });

    private IActionResult Conflito() => Conflict(new
    {
        mensagem = "A revisão mudou. Atualize os dados antes de continuar."
    });

    private async Task<IActionResult> Executar(
        Func<Task<IActionResult>> acao,
        CancellationToken token)
    {
        try
        {
            return await acao();
        }
        catch (OperationCanceledException)
            when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Não expor informações internas,
            // consultas, credenciais ou dados privados.
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new
                {
                    mensagem = "Não foi possível concluir a operação. Confira os registros antes de tentar novamente."
                });
        }
    }
}