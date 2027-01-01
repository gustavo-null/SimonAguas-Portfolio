using System.ComponentModel.DataAnnotations;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.DTOs.ContasReceber;

public class RegistrarPagamentoDto
{
    public Guid? IdSincronizacao { get; set; }

    [EnumDataType(typeof(FormaPagamento))]
    public FormaPagamento FormaPagamento { get; set; }

    [Range(typeof(decimal), "0.01", "9999999999.99",
        ParseLimitsInInvariantCulture = true)]
    public decimal Valor { get; set; }

    public DateTimeOffset? DataPagamento { get; set; }
}