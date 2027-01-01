using System.ComponentModel.DataAnnotations;

namespace SimonAguas.API.DTOs.Estoque;

public class RegistrarEntradaDto
{
    public Guid? IdSincronizacao { get; set; }

    [Range(1, int.MaxValue)]
    public int ProdutoId { get; set; }

    [Range(1, int.MaxValue)]
    public int Quantidade { get; set; }

    [Range(typeof(decimal), "0.01", "9999999999.99",
        ParseLimitsInInvariantCulture = true)]
    public decimal CustoUnitario { get; set; }

    public DateTimeOffset? DataMovimentacao { get; set; }
}