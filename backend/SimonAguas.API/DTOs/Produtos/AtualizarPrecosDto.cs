using System.ComponentModel.DataAnnotations;

namespace SimonAguas.API.DTOs.Produtos;

public class AtualizarPrecosDto
{
    [Range(typeof(decimal), "0.01", "9999999999.99",
        ParseLimitsInInvariantCulture = true)]
    public decimal PrecoTroca { get; set; }

    [Range(typeof(decimal), "0.01", "9999999999.99",
        ParseLimitsInInvariantCulture = true)]
    public decimal? PrecoCompleto { get; set; }

    [Range(typeof(decimal), "0.01", "9999999999.99", ParseLimitsInInvariantCulture = true)]
    public decimal? AdicionalTransferencia { get; set; }
}
