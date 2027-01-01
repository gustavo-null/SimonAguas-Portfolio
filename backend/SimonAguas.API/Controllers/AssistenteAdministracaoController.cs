using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos.Assistente;

namespace SimonAguas.API.Controllers;

// Revisões privadas, vinculadas à conta e ao conteúdo confirmado. As rotas
// nunca recebem instruções do Gemini nem modificam vendas existentes.
[ApiController]
[Authorize]
[ValidateAntiForgeryToken]
[Route("api/assistente/administracao")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("assistente")]
[RequestSizeLimit(32768)]
public sealed class AssistenteAdministracaoController(
    SimonAguasContexto banco,
    CadastroClienteAssistenteServico cadastro,
    RegistroClienteAssistenteServico registro,
    IWebHostEnvironment ambiente,
    IOptions<ConfiguracaoAcessoAssistente> acesso,
    IDataProtectionProvider protecao) : ControllerBase
{
    private ITimeLimitedDataProtector Protetor<T>() =>
        protecao.CreateProtector("SimonAguas.Assistente.Administracao.v1." + typeof(T).Name).ToTimeLimitedDataProtector();
    private const decimal Limite = 9999999999.99m;

    private IActionResult? Impedimento()
    {
        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acesso)) return NotFound();
        if (User.Identity?.IsAuthenticated != true ||
            string.IsNullOrWhiteSpace(User.FindFirstValue(ClaimTypes.NameIdentifier)))
            return Unauthorized();
        return null;
    }

    private string Usuario => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private string Selar<T>(T dados) =>
        Protetor<T>().Protect(JsonSerializer.Serialize(dados), TimeSpan.FromMinutes(10));

    private T? Abrir<T>(ConfirmacaoDto dto) where T : class
    {
        if (!dto.Confirmado || string.IsNullOrWhiteSpace(dto.Revisao) || dto.Revisao.Length > 20000)
            return null;
        try { return JsonSerializer.Deserialize<T>(Protetor<T>().Unprotect(dto.Revisao)); }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException or ArgumentException)
        { return null; }
    }

    [HttpPost("clientes/revisar")]
    public async Task<IActionResult> RevisarCliente(ClienteDto dto, CancellationToken token)
    {
        if (Impedimento() is { } impedimento) return impedimento;
        // Cadastro avulso: não é um pedido e não exige endereço de entrega.
        var revisao = await cadastro.RevisarAsync(new(dto.Nome, dto.Telefone, dto.Endereco,
            dto.PontoReferencia, false), token);
        return Ok(new
        {
            somenteRevisao = true,
            dados = revisao.Dados,
            revisao.Pendencias,
            revisao.Avisos,
            revisao.Busca,
            revisao.RevisaoCompleta,
            revisao = revisao.RevisaoCompleta
                ? Selar(new ClienteSelado(Usuario, Guid.NewGuid(), revisao)) : null
        });
    }

    [HttpPost("clientes/confirmar")]
    public async Task<IActionResult> ConfirmarCliente(ConfirmacaoDto dto, CancellationToken token)
    {
        if (Impedimento() is { } impedimento) return impedimento;
        var selado = Abrir<ClienteSelado>(dto);
        if (selado is null || selado.Usuario != Usuario)
            return BadRequest(new { mensagem = "Confirmação inválida ou expirada. Revise novamente." });

        var resultado = await registro.RegistrarAsync(selado.Revisao, selado.Id, true, token);
        if (resultado.Situacao is not ("cadastrado" or "ja_cadastrado"))
            return Conflict(new { mensagem = resultado.Mensagem });
        return Ok(new { finalizado = true, resultado.Situacao, resultado.Cliente, resultado.Mensagem });
    }

    [HttpPost("clientes-edicao/revisar")]
    public async Task<IActionResult> RevisarEdicaoCliente(EditarClienteDto dto, CancellationToken token)
    {
        if (Impedimento() is { } impedimento) return impedimento;
        var cliente = await banco.Clientes.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == dto.ClienteId && c.Ativo, token);
        if (cliente is null) return NotFound(new { mensagem = "Cliente ativo não encontrado." });

        var antes = DadosCliente.De(cliente);
        var revisao = await cadastro.RevisarAsync(new(dto.Nome, dto.Telefone, dto.Endereco,
            dto.PontoReferencia, false), token, cliente.Id);
        var depois = DadosCliente.De(revisao.Dados);
        if (antes == depois)
            return BadRequest(new { mensagem = "Nenhum dado foi alterado." });
        return Ok(new
        {
            somenteRevisao = true, clienteId = cliente.Id, antes,
            dados = revisao.Dados, revisao.Pendencias, revisao.Avisos, revisao.Busca,
            revisao.RevisaoCompleta,
            revisao = revisao.RevisaoCompleta
                ? Selar(new EdicaoSelada(Usuario, cliente.Id, antes, depois,
                    revisao.CadastrosComMesmoEndereco)) : null
        });
    }

    [HttpPost("clientes-edicao/confirmar")]
    public async Task<IActionResult> ConfirmarEdicaoCliente(ConfirmacaoDto dto, CancellationToken token)
    {
        if (Impedimento() is { } impedimento) return impedimento;
        var selado = Abrir<EdicaoSelada>(dto);
        if (selado is null || selado.Usuario != Usuario || selado.Antes is null || selado.Depois is null)
            return BadRequest(new { mensagem = "Confirmação inválida ou expirada. Revise novamente." });

        await using var transacao = banco.Database.IsRelational()
            ? await banco.Database.BeginTransactionAsync(IsolationLevel.Serializable, token)
            : null;
        var cliente = await banco.Clientes.SingleOrDefaultAsync(c => c.Id == selado.ClienteId && c.Ativo, token);
        if (cliente is null) return Conflict(new { mensagem = "O cadastro não está mais disponível." });
        var atual = DadosCliente.De(cliente);
        if (atual != selado.Antes && atual != selado.Depois)
            return Conflict(new { mensagem = "O cadastro mudou depois da revisão. Confira os dados atuais." });

        var jaIgual = atual == selado.Depois;
        if (!jaIgual)
        {
            var d = selado.Depois;
            var revisao = await cadastro.RevisarAsync(new(d.Nome, d.Telefone, d.Endereco,
                d.PontoReferencia, false), token, cliente.Id);
            if (!revisao.RevisaoCompleta || DadosCliente.De(revisao.Dados) != d ||
                revisao.CadastrosComMesmoEndereco != selado.MesmoEndereco)
                return Conflict(new { mensagem = "Os dados ou possíveis duplicidades mudaram. Revise novamente." });
            cliente.Nome = d.Nome!;
            cliente.Telefone = d.Telefone;
            cliente.Endereco = d.Endereco;
            cliente.PontoReferencia = d.PontoReferencia;
            await banco.SaveChangesAsync(token);
        }
        if (transacao is not null) await transacao.CommitAsync(token);
        return Ok(new
        {
            finalizado = true, situacao = jaIgual ? "ja_corresponde" : "atualizado",
            cliente = new { cliente.Id, cliente.Nome }
        });
    }

    [HttpPost("precos/revisar")]
    public async Task<IActionResult> RevisarPreco(PrecoDto dto, CancellationToken token)
    {
        if (Impedimento() is { } impedimento) return impedimento;
        if (dto.ProdutoId <= 0 || !PrecoValido(dto.Valor) ||
            dto.Modalidade is not ("troca" or "completo" or "adicional"))
            return BadRequest(new { mensagem = "Confira o produto, a modalidade e o valor positivo (até duas casas decimais)." });

        var produto = await banco.Produtos.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == dto.ProdutoId && p.Ativo, token);
        if (produto is null) return NotFound(new { mensagem = "Produto ativo não encontrado." });

        var antes = Precos.De(produto);
        if (dto.Modalidade == "completo" && antes.Completo is null)
            return BadRequest(new { mensagem = "O completo deste produto tem preço negociado. Essa modalidade não será alterada." });
        var depois = dto.Modalidade switch
        {
            "troca" => antes with { Troca = dto.Valor },
            "completo" => antes with { Completo = dto.Valor },
            _ => antes with { Adicional = dto.Valor }
        };
        if (!Validos(depois))
            return BadRequest(new { mensagem = "Confira os preços e o valor final da transferência." });
        if (antes == depois)
            return BadRequest(new { mensagem = "Esse já é o valor cadastrado. Nenhuma alteração é necessária." });

        return Ok(new
        {
            somenteRevisao = true, produtoId = produto.Id, produto = produto.Nome,
            antes, depois,
            revisao = Selar(new PrecoSelado(Usuario, produto.Id, produto.Nome, antes, depois))
        });
    }

    [HttpPost("precos/confirmar")]
    public async Task<IActionResult> ConfirmarPreco(ConfirmacaoDto dto, CancellationToken token)
    {
        if (Impedimento() is { } impedimento) return impedimento;
        var selado = Abrir<PrecoSelado>(dto);
        if (selado is null || selado.Usuario != Usuario || selado.Antes is null ||
            selado.Depois is null || !Validos(selado.Depois))
            return BadRequest(new { mensagem = "Confirmação inválida ou expirada. Revise novamente." });

        // Uma comparação e atualização atômicas no MySQL impedem sobrescrever
        // valores alterados por outro dispositivo entre a revisão e a confirmação.
        await using var transacao = banco.Database.IsRelational()
            ? await banco.Database.BeginTransactionAsync(IsolationLevel.Serializable, token)
            : null;
        var produto = await banco.Produtos.SingleOrDefaultAsync(p => p.Id == selado.ProdutoId && p.Ativo, token);
        if (produto is null || produto.Nome != selado.Produto)
            return Conflict(new { mensagem = "O produto mudou. Prepare uma nova revisão." });
        var atual = Precos.De(produto);
        if (atual != selado.Antes && atual != selado.Depois)
            return Conflict(new { mensagem = "Os preços mudaram depois da revisão. Confira os valores atuais antes de alterar." });

        var jaIgual = atual == selado.Depois;
        if (!jaIgual)
        {
            produto.PrecoTroca = selado.Depois.Troca;
            produto.PrecoCompleto = selado.Depois.Completo;
            produto.AdicionalTransferencia = selado.Depois.Adicional;
            await banco.SaveChangesAsync(token);
        }
        if (transacao is not null) await transacao.CommitAsync(token);
        return Ok(new
        {
            finalizado = true,
            situacao = jaIgual ? "ja_corresponde" : "atualizado",
            produtoId = produto.Id, produto = produto.Nome, precos = Precos.De(produto)
        });
    }

    [HttpPost("precos-lote/revisar")]
    public async Task<IActionResult> RevisarLote(PrecoLoteDto dto, CancellationToken token)
    {
        if (Impedimento() is { } impedimento) return impedimento;
        if (dto.Escopo is not ("todos" or "produto") ||
            (dto.Escopo == "todos" ? dto.ProdutoId is not null : dto.ProdutoId is null or <= 0) ||
            dto.Modalidade is not ("troca" or "completo" or "adicional") ||
            dto.Modo is not ("fixar" or "somar" or "percentual") || dto.Valor == 0 ||
            dto.Valor < -Limite || dto.Valor > Limite || decimal.Round(dto.Valor, 2) != dto.Valor ||
            (dto.Modo == "fixar" && dto.Valor < 0) ||
            (dto.Modo == "percentual" && (dto.Valor <= -100 || dto.Valor > 10000)))
            return BadRequest(new { mensagem = "Confira modalidade, operação e valor do reajuste." });
        var produtos = await banco.Produtos.AsNoTracking().Where(p => p.Ativo &&
            (dto.ProdutoId == null || p.Id == dto.ProdutoId)).OrderBy(p => p.Id).Take(51).ToListAsync(token);
        if (produtos.Count is 0 or > 50)
            return BadRequest(new { mensagem = "Selecione entre 1 e 50 produtos ativos." });
        var itens = new List<PrecoItem>();
        foreach (var p in produtos)
        {
            var antes = Precos.De(p);
            decimal? baseValor = dto.Modalidade switch
            { "troca" => antes.Troca, "completo" => antes.Completo, _ => antes.Adicional };
            if (baseValor is null)
                return BadRequest(new { mensagem = "Há preço completo negociado no escopo. Selecione um produto com preço fixo." });
            var valor = dto.Modo switch
            {
                "fixar" => dto.Valor,
                "somar" => baseValor.Value + dto.Valor,
                _ => decimal.Round(baseValor.Value * (1 + dto.Valor / 100), 2, MidpointRounding.AwayFromZero)
            };
            var depois = dto.Modalidade switch
            {
                "troca" => antes with { Troca = valor },
                "completo" => antes with { Completo = valor },
                _ => antes with { Adicional = valor }
            };
            if (!Validos(depois)) return BadRequest(new { mensagem = "O reajuste gera um preço inválido. Nenhum produto foi alterado." });
            itens.Add(new(p.Id, p.Nome, antes, depois));
        }
        if (itens.All(i => i.Antes == i.Depois))
            return BadRequest(new { mensagem = "Nenhum preço seria alterado." });
        var revisao = Selar(new LoteSelado(Usuario, dto.ProdutoId, itens));
        if (revisao.Length > 20000)
            return BadRequest(new { mensagem = "O lote é grande demais. Divida o reajuste." });
        return Ok(new { somenteRevisao = true, itens, revisao });
    }

    [HttpPost("precos-lote/confirmar")]
    public async Task<IActionResult> ConfirmarLote(ConfirmacaoDto dto, CancellationToken token)
    {
        if (Impedimento() is { } impedimento) return impedimento;
        var lote = Abrir<LoteSelado>(dto);
        if (lote is null || lote.Usuario != Usuario || lote.Itens.Count is 0 or > 50 ||
            lote.Itens.Any(i => !Validos(i.Depois)))
            return BadRequest(new { mensagem = "Confirmação inválida ou expirada. Revise novamente." });
        await using var transacao = banco.Database.IsRelational()
            ? await banco.Database.BeginTransactionAsync(IsolationLevel.Serializable, token) : null;
        var produtos = await banco.Produtos.Where(p => p.Ativo &&
            (lote.ProdutoId == null || p.Id == lote.ProdutoId)).OrderBy(p => p.Id).Take(51).ToListAsync(token);
        if (!produtos.Select(p => p.Id).SequenceEqual(lote.Itens.Select(i => i.ProdutoId)) ||
            produtos.Where((p, i) => p.Nome != lote.Itens[i].Produto).Any())
            return Conflict(new { mensagem = "O catálogo mudou. Revise novamente." });
        var todosAntes = produtos.Select((p, i) => Precos.De(p) == lote.Itens[i].Antes).All(x => x);
        var todosDepois = produtos.Select((p, i) => Precos.De(p) == lote.Itens[i].Depois).All(x => x);
        if (!todosAntes && !todosDepois)
            return Conflict(new { mensagem = "Os preços mudaram. Nenhum reajuste foi aplicado." });
        if (!todosDepois)
        {
            for (int i = 0; i < produtos.Count; i++)
            {
                var d = lote.Itens[i].Depois;
                produtos[i].PrecoTroca = d.Troca;
                produtos[i].PrecoCompleto = d.Completo;
                produtos[i].AdicionalTransferencia = d.Adicional;
            }
            await banco.SaveChangesAsync(token);
        }
        if (transacao is not null) await transacao.CommitAsync(token);
        return Ok(new { finalizado = true, situacao = todosDepois ? "ja_corresponde" : "atualizado", itens = lote.Itens });
    }

    private sealed record PrecoItem(int ProdutoId, string Produto, Precos Antes, Precos Depois);
    private sealed record LoteSelado(string Usuario, int? ProdutoId, List<PrecoItem> Itens);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record PrecoLoteDto(string? Escopo, int? ProdutoId, string? Modalidade, string? Modo, decimal Valor);

    private static bool PrecoValido(decimal valor) =>
        valor > 0 && valor <= Limite && decimal.Round(valor, 2) == valor;

    private static bool Validos(Precos precos) =>
        PrecoValido(precos.Troca) && PrecoValido(precos.Adicional) &&
        (!precos.Completo.HasValue || PrecoValido(precos.Completo.Value)) &&
        precos.Troca + precos.Adicional <= Limite;

    private sealed record ClienteSelado(string Usuario, Guid Id, RevisaoCadastroClienteAssistenteDto Revisao);
    private sealed record EdicaoSelada(string Usuario, int ClienteId, DadosCliente Antes,
        DadosCliente Depois, int MesmoEndereco);
    public sealed record DadosCliente(string? Nome, string? Telefone, string? Endereco, string? PontoReferencia)
    {
        public static DadosCliente De(Cliente c) => new(c.Nome, c.Telefone, c.Endereco, c.PontoReferencia);
        public static DadosCliente De(RascunhoClienteAssistenteDto c) =>
            new(c.Nome, c.Telefone, c.Endereco, c.PontoReferencia);
    }
    private sealed record PrecoSelado(string Usuario, int ProdutoId, string Produto, Precos Antes, Precos Depois);
    public sealed record Precos(decimal Troca, decimal? Completo, decimal Adicional)
    {
        public decimal Transferencia => Troca + Adicional;
        public static Precos De(Produto produto) =>
            new(produto.PrecoTroca, produto.PrecoCompleto, produto.AdicionalTransferencia);
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record ClienteDto(string? Nome, string? Telefone, string? Endereco, string? PontoReferencia);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record EditarClienteDto(int ClienteId, string? Nome, string? Telefone, string? Endereco, string? PontoReferencia);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record PrecoDto(int ProdutoId, string? Modalidade, decimal Valor);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record ConfirmacaoDto(string? Revisao, bool Confirmado);
}
