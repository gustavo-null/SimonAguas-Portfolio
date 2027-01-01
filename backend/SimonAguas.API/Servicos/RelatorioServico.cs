using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Relatorios;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos;

public class RelatorioServico
{
    private readonly SimonAguasContexto _contexto;

    private static readonly TimeZoneInfo FusoHorario =
        TimeZoneInfo.FindSystemTimeZoneById("America/Fortaleza");

    public RelatorioServico(SimonAguasContexto contexto)
    {
        _contexto = contexto;
    }

    // Resumo financeiro por período
    public async Task<ResumoFinanceiroDto> ObterResumoAsync(
        DateOnly dataInicio,
        DateOnly dataFim)
    {
        if (dataInicio > dataFim)
            throw new ArgumentException(
                "A data inicial não pode ser maior que a data final.");

        if (dataFim == DateOnly.MaxValue)
            throw new ArgumentException("Data final inválida.");

        var inicioUtc = ConverterParaUtc(dataInicio);
        var fimUtc = ConverterParaUtc(dataFim.AddDays(1));

        // Vendas realizadas no período
        var vendas = _contexto.Vendas
            .AsNoTracking()
            .Where(v =>
                v.DataVenda >= inicioUtc &&
                v.DataVenda < fimUtc);

        // Uma linha por venda, sem repetir o valor total por item.
        var resumoVendas = await vendas
            .OrderBy(v => v.Id)
            .Select(v => new
            {
                v.Id,
                v.ValorTotal,
                Quantidade = v.Itens.Sum(i => (int?)i.Quantidade) ?? 0,
                Adicionais = v.Itens.Sum(i => (decimal?)(i.Quantidade * i.AdicionalUnitario)) ?? 0m,
                Transferidos = v.Itens.Where(i => i.Modalidade == ModalidadeVenda.Transferencia)
                    .Sum(i => (int?)i.Quantidade) ?? 0,
                CustoConhecido = v.Itens
                    .Where(i => i.CustoUnitario.HasValue)
                    .Sum(i => i.Quantidade * i.CustoUnitario) ?? 0m,
                FaltaCusto = v.Itens.Any(i => i.CustoUnitario == null)
            })
            .ToListAsync();

        var quantidadeVendas = resumoVendas.Count;
        var totalVendido = resumoVendas.Sum(v => v.ValorTotal);
        var garrafoesVendidos = resumoVendas.Sum(v => v.Quantidade);
        var custoConhecido = resumoVendas.Sum(v => v.CustoConhecido);

        // Zero é um custo válido. Null significa que o custo é desconhecido.
        var vendasComCustoIncompleto = resumoVendas
            .Where(v => v.FaltaCusto || v.Quantidade == 0)
            .Select(v => v.Id)
            .ToList();

        decimal? custoProdutosVendidos = vendasComCustoIncompleto.Count == 0
            ? custoConhecido
            : null;

        // Pagamentos recebidos no período
        var pagamentos = _contexto.Pagamentos
            .AsNoTracking()
            .Where(p =>
                p.DataPagamento >= inicioUtc &&
                p.DataPagamento < fimUtc);

        var totalDinheiro = await pagamentos
            .Where(p =>
                p.FormaPagamento == FormaPagamento.Dinheiro)
            .SumAsync(p => (decimal?)p.Valor) ?? 0m;

        var totalPix = await pagamentos
            .Where(p =>
                p.FormaPagamento == FormaPagamento.Pix)
            .SumAsync(p => (decimal?)p.Valor) ?? 0m;

        var totalRecebido = totalDinheiro + totalPix;

        // Pendências existentes até o final do período
        var contas = await _contexto.ContasReceber
            .AsNoTracking()
            .Where(c => c.Venda.DataVenda < fimUtc)
            .Select(c => new
            {
                c.TipoPendencia,
                c.Venda.ValorTotal,

                ValorRecebido = c.Venda.Pagamentos
                    .Where(p => p.DataPagamento < fimUtc)
                    .Sum(p => (decimal?)p.Valor) ?? 0m
            })
            .ToListAsync();

        var totalFiadoPendente = contas
            .Where(c =>
                c.TipoPendencia == TipoPendencia.Fiado)
            .Sum(c => Math.Max(
                0m, c.ValorTotal - c.ValorRecebido));

        var totalPixPendente = contas
            .Where(c =>
                c.TipoPendencia == TipoPendencia.PixPendente)
            .Sum(c => Math.Max(
                0m, c.ValorTotal - c.ValorRecebido));

        var totalPendente =
            totalFiadoPendente + totalPixPendente;

        // Despesas realizadas no período
        var despesas = _contexto.Despesas
            .AsNoTracking()
            .Where(d =>
                d.DataDespesa >= inicioUtc &&
                d.DataDespesa < fimUtc);

        var totalDespesas = await despesas
            .SumAsync(d => (decimal?)d.Valor) ?? 0m;

        var totalCompraAgua = await despesas
            .Where(d =>
                d.CategoriaDespesa.Nome == "Compra de água")
            .SumAsync(d => (decimal?)d.Valor) ?? 0m;

        var totalOutrasDespesas =
            totalDespesas - totalCompraAgua;

        // Resultado financeiro
        var saldoCaixa = totalRecebido - totalDespesas;

        // O custo da água vendida já entra no lucro bruto.
        // As compras de estoque são descontadas integralmente apenas no caixa.
        var lucroBruto = totalVendido - custoProdutosVendidos;
        var lucroEstimado = lucroBruto - totalOutrasDespesas;

        return new ResumoFinanceiroDto
        {
            DataInicio = dataInicio,
            DataFim = dataFim,

            QuantidadeVendas = quantidadeVendas,
            GarrafoesVendidos = garrafoesVendidos,
            TotalVendido = totalVendido,
            TotalAdicionalTransferencia = resumoVendas.Sum(v => v.Adicionais),
            GarrafoesTransferidos = resumoVendas.Sum(v => v.Transferidos),

            TotalDinheiro = totalDinheiro,
            TotalPix = totalPix,
            TotalRecebido = totalRecebido,

            TotalFiadoPendente = totalFiadoPendente,
            TotalPixPendente = totalPixPendente,
            TotalPendente = totalPendente,

            TotalCompraAgua = totalCompraAgua,
            TotalOutrasDespesas = totalOutrasDespesas,
            TotalDespesas = totalDespesas,

            SaldoCaixa = saldoCaixa,
            VendasComCustoIncompleto = vendasComCustoIncompleto,
            CustoConhecido = custoConhecido,
            CustoProdutosVendidos = custoProdutosVendidos,
            LucroBruto = lucroBruto,
            LucroEstimado = lucroEstimado
        };
    }

    // Resumo diário
    public Task<ResumoFinanceiroDto> ObterResumoDiarioAsync(
        DateOnly? data = null)
    {
        var dia = data ?? ObterDataAtual();

        return ObterResumoAsync(dia, dia);
    }

    // Resumo semanal, de segunda a domingo
    public Task<ResumoFinanceiroDto> ObterResumoSemanalAsync(
        DateOnly? data = null)
    {
        var dia = data ?? ObterDataAtual();

        var diasDesdeSegunda =
            ((int)dia.DayOfWeek + 6) % 7;

        var inicio = dia.AddDays(-diasDesdeSegunda);
        var fim = inicio.AddDays(6);

        return ObterResumoAsync(inicio, fim);
    }

    // Resumo mensal
    public Task<ResumoFinanceiroDto> ObterResumoMensalAsync(
        DateOnly? data = null)
    {
        var dia = data ?? ObterDataAtual();

        var inicio = new DateOnly(dia.Year, dia.Month, 1);

        var fim = new DateOnly(
            dia.Year,
            dia.Month,
            DateTime.DaysInMonth(dia.Year, dia.Month));

        return ObterResumoAsync(inicio, fim);
    }

    // Data atual no horário de Fortaleza
    private static DateOnly ObterDataAtual()
    {
        return DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.UtcNow, FusoHorario));
    }

    // Conversão do horário local para UTC
    private static DateTime ConverterParaUtc(DateOnly data)
    {
        var horarioLocal = data.ToDateTime(TimeOnly.MinValue);

        return TimeZoneInfo.ConvertTimeToUtc(
            horarioLocal, FusoHorario);
    }
}
