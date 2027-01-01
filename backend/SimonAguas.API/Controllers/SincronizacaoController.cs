using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.ContasReceber;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Servicos;

namespace SimonAguas.API.Controllers;

[ApiController]
[Authorize]
[Route("api/sincronizacao")]
public sealed class SincronizacaoController(
    SimonAguasContexto contexto,
    VendaServico vendas,
    ContaReceberServico contas) : ControllerBase
{
    // GET api/sincronizacao/dados
    // Uma carga completa. A fila de operações pendentes do celular é separada.
    [HttpGet("dados")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ObterDados(CancellationToken cancelamento)
    {
        // Todas as leituras devem enxergar o mesmo estado do banco.
        await using var leitura = await contexto.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.RepeatableRead, cancelamento);
        var geradoEmUtc = DateTime.UtcNow;

        var clientes = await contexto.Clientes.AsNoTracking()
            .Where(c => c.Ativo)
            .OrderBy(c => c.Nome).ThenBy(c => c.Id)
            .Select(c => new
            {
                c.Id, c.IdSincronizacao, c.Nome, c.Telefone,
                c.Endereco, c.PontoReferencia
            })
            .ToListAsync(cancelamento);

        var produtos = await contexto.Produtos.AsNoTracking()
            .Where(p => p.Ativo)
            .OrderBy(p => p.Nome).ThenBy(p => p.Id)
            .Select(p => new
            {
                p.Id, p.IdSincronizacao, p.Nome, p.PrecoTroca,
                p.PrecoCompleto, p.ControlaEstoque, p.AdicionalTransferencia
            })
            .ToListAsync(cancelamento);

        // Uma conta ainda pode precisar de quitação após a inativação do cliente.
        var abertas = await contexto.ContasReceber.AsNoTracking()
            .Where(c => c.Venda.ValorTotal >
                (c.Venda.Pagamentos.Sum(p => (decimal?)p.Valor) ?? 0m))
            .OrderBy(c => c.DataVencimento == null).ThenBy(c => c.DataVencimento)
            .ThenBy(c => c.Venda.DataVenda).ThenBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.IdSincronizacao,
                c.VendaId,
                VendaIdSincronizacao = c.Venda.IdSincronizacao,
                c.Venda.ClienteId,
                NomeCliente = c.Venda.Cliente.Nome,
                c.Venda.DataVenda,
                c.TipoPendencia,
                c.DataVencimento,
                c.Venda.ValorTotal,
                Recebido = c.Venda.Pagamentos.Sum(p => (decimal?)p.Valor) ?? 0m
            })
            .ToListAsync(cancelamento);

        // Mesmo com cliente inativo, o garrafão pode ser devolvido.
        var pendentes = await contexto.EmprestimosGarrafao.AsNoTracking()
            .Where(e => e.Saldo > 0)
            .OrderBy(e => e.DataEmprestimo == null).ThenBy(e => e.DataEmprestimo).ThenBy(e => e.Id)
            .Select(e => new
            {
                e.Id, e.IdSincronizacao, e.ClienteId, NomeCliente = e.Cliente.Nome,
                e.Cliente.Telefone, e.ProdutoId, NomeProduto = e.Produto.Nome,
                e.VendaId, VendaIdSincronizacao = e.Venda == null ? (Guid?)null : e.Venda.IdSincronizacao,
                e.DataEmprestimo, e.Quantidade, e.Saldo, e.RegistradoPor
            }).ToListAsync(cancelamento);

        await leitura.CommitAsync(cancelamento);

        var emprestimos = pendentes.Select(e => new
        {
            e.Id, e.IdSincronizacao, e.ClienteId, e.NomeCliente, e.Telefone,
            e.ProdutoId, e.NomeProduto, e.VendaId, e.VendaIdSincronizacao,
            DataEmprestimo = e.DataEmprestimo is DateTime inicio
                ? DateOnly.FromDateTime(inicio.AddHours(-3)) : (DateOnly?)null,
            e.Quantidade, e.Saldo, e.RegistradoPor
        }).ToList();

        var contasReceber = abertas.Select(c => new
        {
            c.Id, c.IdSincronizacao, c.VendaId,
            // Chave usada na rota de sincronização do pagamento.
            c.VendaIdSincronizacao,
            c.ClienteId, c.NomeCliente,
            DataVenda = DateTime.SpecifyKind(c.DataVenda, DateTimeKind.Utc),
            TipoPendencia = c.TipoPendencia.ToString(),
            DataVencimento = c.DataVencimento is DateTime dia
                ? DateOnly.FromDateTime(dia) : (DateOnly?)null,
            c.ValorTotal,
            ValorRecebido = c.Recebido,
            SaldoPendente = c.ValorTotal - c.Recebido
        }).ToList();

        return Ok(new
        {
            versao = 1,
            geradoEmUtc,
            clientes,
            produtos,
            contasReceber,
            emprestimos
        });
    }

    // Um lançamento por requisição. Reenviar sempre com o mesmo identificador.
    [Consumes("application/json")]
    [HttpPost("vendas")]
    public async Task<IActionResult> SincronizarVenda(CriarVendaDto dto)
    {
        if (dto.IdSincronizacao is not Guid chave || chave == Guid.Empty ||
            dto.DataVenda is not DateTimeOffset data)
            return BadRequest("Informe o identificador e a data original da venda.");

        if (dto.Itens == null || dto.Itens.Count == 0 || dto.Itens.Any(i =>
            i == null || !i.PrecoUnitarioEsperado.HasValue ||
            i.PrecoUnitarioEsperado.Value <= 0 ||
            decimal.Round(i.PrecoUnitarioEsperado.Value, 2) != i.PrecoUnitarioEsperado.Value))
            return BadRequest("Informe o preço unitário registrado no celular para cada item.");

        if (dto.FormaPagamento.HasValue == dto.TipoPendencia.HasValue ||
            (dto.FormaPagamento.HasValue && dto.DataVencimento.HasValue))
            return BadRequest("Confira o pagamento e a pendência da venda.");

        // O banco guarda microssegundos. Normalizar antes de gravar e comparar.
        dto.DataVenda = EmMicrossegundos(data);
        var r = await vendas.RegistrarAsync(dto);
        if (r.Erro != null) return Conflict(new { mensagem = r.Erro });
        if (r.Venda == null) return Problem("Não foi possível registrar a venda.");

        return StatusCode(r.JaExistia ? 200 : 201, new
        {
            r.JaExistia,
            Venda = VendaServico.ConverterParaDto(r.Venda)
        });
    }

    // O celular pode conhecer apenas o GUID da venda, sem o ID numérico do MySQL.
    [Consumes("application/json")]
    [HttpPost("vendas/{idVenda:guid}/pagamentos")]
    public async Task<IActionResult> SincronizarPagamento(
        Guid idVenda, RegistrarPagamentoDto dto)
    {
        if (idVenda == Guid.Empty || dto.IdSincronizacao is not Guid chave ||
            chave == Guid.Empty || dto.DataPagamento is not DateTimeOffset data)
            return BadRequest("Informe os identificadores da venda e do pagamento e a data original.");

        var vendaId = await contexto.Vendas.AsNoTracking()
            .Where(v => v.IdSincronizacao == idVenda)
            .Select(v => (int?)v.Id)
            .SingleOrDefaultAsync();

        if (!vendaId.HasValue)
            return Conflict(new
            {
                codigo = "venda_nao_sincronizada",
                mensagem = "Envie a venda antes de enviar o pagamento."
            });

        var instante = EmMicrossegundos(data);
        dto.DataPagamento = instante;
        var r = await contas.RegistrarPagamentoAsync(vendaId.Value, dto);
        if (r.Erro != null) return Conflict(new { mensagem = r.Erro });
        if (r.Pagamento == null) return Problem("Não foi possível registrar o pagamento.");

        var pagamento = r.Pagamento;
        if (r.JaExistia && pagamento.DataPagamento.Ticks != instante.UtcDateTime.Ticks)
            return Conflict(new { mensagem = "O pagamento já foi enviado com outra data." });

        return StatusCode(r.JaExistia ? 200 : 201, new
        {
            r.JaExistia,
            pagamento.Id,
            pagamento.RegistradoPor,
            pagamento.IdSincronizacao,
            pagamento.VendaId,
            pagamento.Valor,
            DataPagamento = DateTime.SpecifyKind(pagamento.DataPagamento, DateTimeKind.Utc),
            FormaPagamento = pagamento.FormaPagamento.ToString()
        });
    }

    private static DateTimeOffset EmMicrossegundos(DateTimeOffset data)
        => data.AddTicks(-(data.Ticks % 10)).ToUniversalTime();
}
