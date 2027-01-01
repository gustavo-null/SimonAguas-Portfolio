using System.ComponentModel.DataAnnotations;

namespace SimonAguas.API.DTOs.Despesas;

public class CriarDespesaDto
{
    public Guid? IdSincronizacao { get; set; }

    [Range(1, int.MaxValue)]
    public int CategoriaDespesaId { get; set; }

    [MaxLength(500)]
    public string? Descricao { get; set; }

    [Range(typeof(decimal), "0.01", "9999999999.99",
        ParseLimitsInInvariantCulture = true)]
    public decimal Valor { get; set; }

    public DateTimeOffset? DataDespesa { get; set; }
}