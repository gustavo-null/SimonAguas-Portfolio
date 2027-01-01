using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Estoque;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos;

public class EstoqueServico
{
    private readonly SimonAguasContexto _contexto;

    private static readonly TimeZoneInfo FusoHorario =
        TimeZoneInfo.FindSystemTimeZoneById("America/Fortaleza");

    public EstoqueServico(SimonAguasContexto contexto)
    {
        _contexto = contexto;
    }

    // Consulta base das movimentações
    private IQueryable<MovimentacaoEstoque> ConsultarMovimentacoes()
    {
        return _contexto.MovimentacoesEstoque
            .AsNoTracking()
            .Include(m => m.Produto);
    }

    // Registro de entrada de mercadoria
    public async Task<(MovimentacaoEstoqueDto? Movimentacao,
        string? Erro, bool JaExistia)>
        RegistrarEntradaAsync(RegistrarEntradaDto dto, string? responsavelId = null)
    {
        if (dto.IdSincronizacao == Guid.Empty)
        {
            return (null,
                "Identificador de sincronização inválido.", false);
        }

        if (dto.Quantidade <= 0)
            return (null, "Quantidade inválida.", false);

        if (dto.CustoUnitario <= 0 ||
            dto.CustoUnitario > 9999999999.99m ||
            dto.CustoUnitario != decimal.Round(dto.CustoUnitario, 2))
        {
            return (null, "Custo unitário inválido.", false);
        }

        var idSincronizacao =
            dto.IdSincronizacao ?? Guid.NewGuid();

        // Verificação de entrada duplicada
        var existente = await BuscarPorSincronizacaoAsync(
            idSincronizacao);

        if (existente != null)
            return ValidarEntradaExistente(existente, dto, responsavelId);

        // Validação do produto
        var produto = await _contexto.Produtos
            .FirstOrDefaultAsync(p =>
                p.Id == dto.ProdutoId && p.Ativo);

        if (produto == null)
            return (null, "Produto não encontrado ou inativo.", false);

        if (!produto.ControlaEstoque)
        {
            return (null,
                "Este produto não possui controle de estoque.", false);
        }

        // Cálculo do custo total da compra
        decimal custoTotal = dto.Quantidade * dto.CustoUnitario;

        if (custoTotal > 9999999999.99m)
        {
            return (null,
                "O custo total ultrapassa o limite permitido.", false);
        }

        // Busca da categoria de compra de água
        var categoriaCompra = await _contexto.CategoriasDespesa
            .FirstOrDefaultAsync(c =>
                c.Nome == "Compra de água" && c.Ativo);

        if (categoriaCompra == null)
        {
            return (null,
                "Categoria de compra de água não encontrada.", false);
        }

        // Criação da movimentação de estoque
        var movimentacao = new MovimentacaoEstoque
        {
            IdSincronizacao = idSincronizacao,
            ProdutoId = produto.Id,
            Produto = produto,
            Tipo = TipoMovimentacao.Entrada,
            Quantidade = dto.Quantidade,
            CustoUnitario = dto.CustoUnitario,

            DataMovimentacao =
                DataOperacao.Normalizar(dto.DataMovimentacao)
        };

        // Criação automática da despesa
        var despesa = new Despesa
        {
            IdSincronizacao = Guid.NewGuid(),
            CategoriaDespesaId = categoriaCompra.Id,
            CategoriaDespesa = categoriaCompra,

            Descricao =
                $"Compra de {dto.Quantidade} unidades de {produto.Nome}",

            Valor = custoTotal,
            DataDespesa = movimentacao.DataMovimentacao
        };

        // Vinculação da movimentação com a despesa
        movimentacao.Despesa = despesa;

        // Registro da entrada e da despesa
        _contexto.Despesas.Add(despesa);
        _contexto.MovimentacoesEstoque.Add(movimentacao);

        try
        {
            await _contexto.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            existente = await BuscarPorSincronizacaoAsync(
                idSincronizacao);

            if (existente != null)
                return ValidarEntradaExistente(existente, dto, responsavelId);

            throw;
        }

        return (ConverterParaDto(movimentacao), null, false);
    }

    // Histórico de movimentações
    public async Task<List<MovimentacaoEstoqueDto>> ListarAsync(
        int? produtoId = null,
        TipoMovimentacao? tipo = null,
        DateOnly? dataInicio = null,
        DateOnly? dataFim = null)
    {
        var consulta = ConsultarMovimentacoes();

        if (produtoId.HasValue)
        {
            consulta = consulta.Where(m =>
                m.ProdutoId == produtoId.Value);
        }

        if (tipo.HasValue)
        {
            consulta = consulta.Where(m =>
                m.Tipo == tipo.Value);
        }

        if (dataInicio.HasValue)
        {
            var inicioUtc = ConverterParaUtc(dataInicio.Value);

            consulta = consulta.Where(m =>
                m.DataMovimentacao >= inicioUtc);
        }

        if (dataFim.HasValue &&
            dataFim.Value != DateOnly.MaxValue)
        {
            var fimUtc = ConverterParaUtc(
                dataFim.Value.AddDays(1));

            consulta = consulta.Where(m =>
                m.DataMovimentacao < fimUtc);
        }

        var movimentacoes = await consulta
            .OrderByDescending(m => m.DataMovimentacao)
            .ThenByDescending(m => m.Id)
            .ToListAsync();

        return movimentacoes
            .Select(ConverterParaDto)
            .ToList();
    }

    // Busca de movimentação pelo ID
    public async Task<MovimentacaoEstoqueDto?> BuscarPorIdAsync(
        int id)
    {
        var movimentacao = await ConsultarMovimentacoes()
            .FirstOrDefaultAsync(m => m.Id == id);

        if (movimentacao == null)
            return null;

        return ConverterParaDto(movimentacao);
    }

    // Resumo semanal do estoque
    public async Task<List<ResumoEstoqueDto>> ResumoSemanalAsync(
        DateOnly? dataReferencia = null)
    {
        var hoje = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.UtcNow, FusoHorario));

        var referencia = dataReferencia ?? hoje;

        // Semana de segunda-feira até domingo
        int diasDesdeSegunda =
            ((int)referencia.DayOfWeek + 6) % 7;

        var dataInicio = referencia.AddDays(-diasDesdeSegunda);
        var dataFim = dataInicio.AddDays(6);

        var inicioUtc = ConverterParaUtc(dataInicio);
        var fimUtc = ConverterParaUtc(dataFim.AddDays(1));

        var produtos = await _contexto.Produtos
            .AsNoTracking()
            .Where(p => p.ControlaEstoque && p.Ativo)
            .OrderBy(p => p.Nome)
            .ToListAsync();

        var movimentacoes = await _contexto.MovimentacoesEstoque
            .AsNoTracking()
            .Where(m =>
                m.DataMovimentacao >= inicioUtc &&
                m.DataMovimentacao < fimUtc)
            .ToListAsync();

        var resumos = new List<ResumoEstoqueDto>();

        foreach (var produto in produtos)
        {
            var movimentosProduto = movimentacoes
                .Where(m => m.ProdutoId == produto.Id)
                .ToList();

            var entradas = movimentosProduto
                .Where(m => m.Tipo == TipoMovimentacao.Entrada)
                .Sum(m => m.Quantidade);

            var saidas = movimentosProduto
                .Where(m => m.Tipo == TipoMovimentacao.Saida)
                .Sum(m => m.Quantidade);

            var custoTotal = movimentosProduto
                .Where(m => m.Tipo == TipoMovimentacao.Entrada)
                .Sum(m =>
                    m.Quantidade * (m.CustoUnitario ?? 0m));

            resumos.Add(new ResumoEstoqueDto
            {
                ProdutoId = produto.Id,
                NomeProduto = produto.Nome,
                DataInicio = dataInicio,
                DataFim = dataFim,
                TotalEntradas = entradas,
                TotalSaidas = saidas,
                Variacao = entradas - saidas,
                CustoTotalEntradas = custoTotal
            });
        }

        return resumos;
    }

    // Busca pelo identificador de sincronização
    private async Task<MovimentacaoEstoque?>
        BuscarPorSincronizacaoAsync(Guid id)
    {
        return await ConsultarMovimentacoes()
            .FirstOrDefaultAsync(m =>
                m.IdSincronizacao == id);
    }

    public async Task<MovimentacaoEstoqueDto?> RecuperarAssistenteAsync(Guid id, string responsavelId)
    {
        var entrada = await ConsultarMovimentacoes().FirstOrDefaultAsync(m =>
            m.IdSincronizacao == id && m.ResponsavelId == responsavelId &&
            m.Tipo == TipoMovimentacao.Entrada && m.DespesaId != null);
        return entrada is null ? null : ConverterParaDto(entrada);
    }

    // Validação de entrada já registrada
    private static (MovimentacaoEstoqueDto? Movimentacao,
        string? Erro, bool JaExistia)
        ValidarEntradaExistente(
            MovimentacaoEstoque existente,
            RegistrarEntradaDto dto, string? responsavelId)
    {
        if ((responsavelId is not null && (existente.ResponsavelId != responsavelId || existente.DespesaId is null)) ||
            existente.Tipo != TipoMovimentacao.Entrada ||
            existente.ProdutoId != dto.ProdutoId ||
            existente.Quantidade != dto.Quantidade ||
            existente.CustoUnitario != dto.CustoUnitario ||
            DataOperacao.Diverge(existente.DataMovimentacao, dto.DataMovimentacao))
        {
            return (null,
                "Identificador utilizado em outra movimentação.",
                false);
        }

        return (ConverterParaDto(existente), null, true);
    }

    // Conversão do horário local para UTC
    private static DateTime ConverterParaUtc(DateOnly data)
    {
        var horarioLocal = data.ToDateTime(TimeOnly.MinValue);

        return TimeZoneInfo.ConvertTimeToUtc(
            horarioLocal, FusoHorario);
    }

    // Conversão da movimentação para DTO
    private static MovimentacaoEstoqueDto ConverterParaDto(
        MovimentacaoEstoque movimentacao)
    {
        return new MovimentacaoEstoqueDto
        {
            Id = movimentacao.Id,
            RegistradoPor = movimentacao.RegistradoPor,
            IdSincronizacao = movimentacao.IdSincronizacao,
            ProdutoId = movimentacao.ProdutoId,
            NomeProduto = movimentacao.Produto.Nome,
            Tipo = movimentacao.Tipo.ToString(),
            Quantidade = movimentacao.Quantidade,
            CustoUnitario = movimentacao.CustoUnitario,

            CustoTotal = movimentacao.Quantidade *
                movimentacao.CustoUnitario,

            DataMovimentacao = DateTime.SpecifyKind(
                movimentacao.DataMovimentacao,
                DateTimeKind.Utc),

            ItemVendaId = movimentacao.ItemVendaId,
            DespesaId = movimentacao.DespesaId
        };
    }
}
