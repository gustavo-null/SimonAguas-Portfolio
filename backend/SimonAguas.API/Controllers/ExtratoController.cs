using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Controllers;

[Authorize]
[ApiController]
[Route("api/relatorios/extrato")]
public sealed class ExtratoController(SimonAguasContexto banco) : ControllerBase
{
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Fortaleza");
    private static DateTime Utc(DateOnly dia) =>
        TimeZoneInfo.ConvertTimeToUtc(dia.ToDateTime(TimeOnly.MinValue), Fuso);

    [HttpGet]
    public async Task<IActionResult> Consultar([FromQuery] DateOnly inicio,
        [FromQuery] DateOnly fim, CancellationToken ct)
    {
        if (inicio == default || fim < inicio || fim == DateOnly.MaxValue)
            return BadRequest("Confira as datas do extrato.");
        var de = Utc(inicio);
        var ate = Utc(fim.AddDays(1));

        // Venda a prazo permanece visível mesmo depois de paga.
        var vendas = await banco.Vendas.AsNoTracking()
            .Where(v => v.DataVenda >= de && v.DataVenda < ate)
            .Select(v => new {
                v.Id, Nome = v.Cliente.Nome, v.DataVenda, v.ValorTotal, v.RegistradoPor,
                v.Entrega, v.EntregaAcompanhada, v.DataEntrega, v.EntreguePor,
                Pendencia = v.ContaReceber == null ? (TipoPendencia?)null : v.ContaReceber.TipoPendencia,
                Itens = v.Itens.Select(i => new {
                    Nome = i.Produto.Nome, i.Quantidade, i.Modalidade
                }).ToList()
            }).ToListAsync(ct);

        // O caixa segue a data do pagamento, inclusive de vendas de outro período.
        var pagamentos = await banco.Pagamentos.AsNoTracking()
            .Where(p => p.DataPagamento >= de && p.DataPagamento < ate)
            .Select(p => new {
                p.Id, p.VendaId, Nome = p.Venda.Cliente.Nome, p.DataPagamento,
                p.Valor, p.FormaPagamento, p.RegistradoPor,
                p.Venda.Entrega, p.Venda.EntregaAcompanhada, p.Venda.DataEntrega, p.Venda.EntreguePor,
                Pendencia = p.Venda.ContaReceber == null ? (TipoPendencia?)null : p.Venda.ContaReceber.TipoPendencia
            }).ToListAsync(ct);

        var despesas = await banco.Despesas.AsNoTracking()
            .Where(d => d.DataDespesa >= de && d.DataDespesa < ate)
            .Select(d => new {
                d.Id, Nome = d.CategoriaDespesa.Nome, d.DataDespesa,
                d.Valor, d.Descricao, d.RegistradoPor
            }).ToListAsync(ct);

        static DateTime Data(DateTime valor) => DateTime.SpecifyKind(valor, DateTimeKind.Utc);
        return Ok(new {
            Vendas = vendas.Select(v => new {
                v.Id, v.Nome, Data = Data(v.DataVenda), Valor = v.ValorTotal, v.RegistradoPor,
                Tipo = v.Pendencia?.ToString(),
                v.Entrega, v.EntregaAcompanhada, v.EntreguePor,
                DataEntrega = v.DataEntrega.HasValue ? (DateTime?)Data(v.DataEntrega.Value) : null,
                Itens = v.Itens.GroupBy(i => new { i.Nome, i.Modalidade })
                    .Select(g => new { g.Key.Nome, Modalidade = g.Key.Modalidade.ToString(),
                        Quantidade = g.Sum(i => i.Quantidade) })
            }),
            Pagamentos = pagamentos.Select(p => new {
                p.Id, p.VendaId, p.Nome, Data = Data(p.DataPagamento), p.Valor, p.RegistradoPor,
                Forma = p.FormaPagamento.ToString(), Tipo = p.Pendencia?.ToString(),
                p.Entrega, p.EntregaAcompanhada, p.EntreguePor,
                DataEntrega = p.DataEntrega.HasValue ? (DateTime?)Data(p.DataEntrega.Value) : null
            }),
            Despesas = despesas.Select(d => new {
                d.Id, d.Nome, Data = Data(d.DataDespesa), d.Valor, d.Descricao, d.RegistradoPor
            })
        });
    }
}
