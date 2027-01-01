using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Despesas;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos;

public class DespesaServico
{
    private readonly SimonAguasContexto _contexto;

    private static readonly TimeZoneInfo FusoHorario =
        TimeZoneInfo.FindSystemTimeZoneById("America/Fortaleza");

    public DespesaServico(SimonAguasContexto contexto)
    {
        _contexto = contexto;
    }

    // Listagem das categorias de despesas
    public async Task<List<CategoriaDespesaDto>> ListarCategoriasAsync()
    {
        return await _contexto.CategoriasDespesa
            .AsNoTracking()
            .Where(c => c.Ativo)
            .OrderBy(c => c.Nome)
            .Select(c => new CategoriaDespesaDto
            {
                Id = c.Id,
                IdSincronizacao = c.IdSincronizacao,
                Nome = c.Nome,
                Ativo = c.Ativo
            })
            .ToListAsync();
    }

    // Consulta base das despesas
    private IQueryable<Despesa> ConsultarDespesas()
    {
        return _contexto.Despesas
            .AsNoTracking()
            .Include(d => d.CategoriaDespesa);
    }

    // Registro de despesa
    public async Task<(DespesaDto? Despesa,
        string? Erro, bool JaExistia)>
        RegistrarAsync(CriarDespesaDto dto, string? responsavelId = null)
    {
        if (dto.IdSincronizacao == Guid.Empty)
        {
            return (null,
                "Identificador de sincronização inválido.", false);
        }

        if (dto.Valor <= 0 ||
            dto.Valor > 9999999999.99m ||
            dto.Valor != decimal.Round(dto.Valor, 2))
        {
            return (null,
                "Informe um valor válido com até duas casas decimais.",
                false);
        }

        var idSincronizacao =
            dto.IdSincronizacao ?? Guid.NewGuid();

        // Verificação de despesa duplicada
        var existente = await BuscarPorSincronizacaoAsync(
            idSincronizacao);

        if (existente != null)
            return ValidarDespesaExistente(existente, dto, responsavelId);

        // Validação da categoria
        var categoria = await _contexto.CategoriasDespesa
            .FirstOrDefaultAsync(c =>
                c.Id == dto.CategoriaDespesaId && c.Ativo);

        if (categoria == null)
        {
            return (null,
                "Categoria não encontrada ou inativa.", false);
        }

        // Compras de água serão registradas pelo estoque
        if (string.Equals(
            categoria.Nome.Trim(),
            "Compra de água",
            StringComparison.OrdinalIgnoreCase))
        {
            return (null,
                "Registre a compra de água pela entrada de estoque.",
                false);
        }

        // Criação da despesa
        var despesa = new Despesa
        {
            IdSincronizacao = idSincronizacao,
            CategoriaDespesaId = categoria.Id,
            CategoriaDespesa = categoria,
            Descricao = dto.Descricao?.Trim(),
            Valor = dto.Valor,

            DataDespesa = DataOperacao.Normalizar(dto.DataDespesa)
        };

        _contexto.Despesas.Add(despesa);

        try
        {
            await _contexto.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            existente = await BuscarPorSincronizacaoAsync(
                idSincronizacao);

            if (existente != null)
                return ValidarDespesaExistente(existente, dto, responsavelId);

            throw;
        }

        return (ConverterParaDto(despesa), null, false);
    }

    // Histórico de despesas
    public async Task<List<DespesaDto>> ListarAsync(
        int? categoriaDespesaId = null,
        DateOnly? dataInicio = null,
        DateOnly? dataFim = null)
    {
        var consulta = ConsultarDespesas();

        if (categoriaDespesaId.HasValue)
        {
            consulta = consulta.Where(d =>
                d.CategoriaDespesaId == categoriaDespesaId.Value);
        }

        if (dataInicio.HasValue)
        {
            var inicioUtc = ConverterParaUtc(dataInicio.Value);

            consulta = consulta.Where(d =>
                d.DataDespesa >= inicioUtc);
        }

        if (dataFim.HasValue &&
            dataFim.Value != DateOnly.MaxValue)
        {
            var fimUtc = ConverterParaUtc(
                dataFim.Value.AddDays(1));

            consulta = consulta.Where(d =>
                d.DataDespesa < fimUtc);
        }

        var despesas = await consulta
            .OrderByDescending(d => d.DataDespesa)
            .ThenByDescending(d => d.Id)
            .ToListAsync();

        return despesas
            .Select(ConverterParaDto)
            .ToList();
    }

    // Busca de despesa pelo ID
    public async Task<DespesaDto?> BuscarPorIdAsync(int id)
    {
        var despesa = await ConsultarDespesas()
            .FirstOrDefaultAsync(d => d.Id == id);

        if (despesa == null)
            return null;

        return ConverterParaDto(despesa);
    }

    // Confirmação do assistente limitada ao responsável autenticado.
    public async Task<DespesaDto?> RecuperarAssistenteAsync(Guid id, string responsavelId)
    {
        var despesa = await ConsultarDespesas().FirstOrDefaultAsync(d =>
            d.IdSincronizacao == id && d.ResponsavelId == responsavelId);
        return despesa is null ? null : ConverterParaDto(despesa);
    }

    // Busca pelo identificador de sincronização
    private async Task<Despesa?> BuscarPorSincronizacaoAsync(Guid id)
    {
        return await ConsultarDespesas()
            .FirstOrDefaultAsync(d =>
                d.IdSincronizacao == id);
    }

    // Validação de despesa já registrada
    private static (DespesaDto? Despesa,
        string? Erro, bool JaExistia)
        ValidarDespesaExistente(
            Despesa existente,
            CriarDespesaDto dto, string? responsavelId)
    {
        if (responsavelId is not null && existente.ResponsavelId != responsavelId)
            return (null, "Identificador utilizado em outra despesa.", false);
        if (existente.CategoriaDespesaId != dto.CategoriaDespesaId ||
            existente.Valor != dto.Valor ||
            existente.Descricao != dto.Descricao?.Trim() ||
            DataOperacao.Diverge(existente.DataDespesa, dto.DataDespesa))
        {
            return (null,
                "Identificador utilizado em outra despesa.",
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

    // Conversão da despesa para DTO
    private static DespesaDto ConverterParaDto(Despesa despesa)
    {
        return new DespesaDto
        {
            Id = despesa.Id,
            RegistradoPor = despesa.RegistradoPor,
            IdSincronizacao = despesa.IdSincronizacao,
            CategoriaDespesaId = despesa.CategoriaDespesaId,
            NomeCategoria = despesa.CategoriaDespesa.Nome,
            Descricao = despesa.Descricao,
            Valor = despesa.Valor,

            DataDespesa = DateTime.SpecifyKind(
                despesa.DataDespesa, DateTimeKind.Utc)
        };
    }
}
