using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.DTOs.Assistente;

// Dados informados pelo operador, não um pedido interpretado pelo Gemini.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class BuscarClienteQuitacaoHttpDto
{
    [MaxLength(100)]
    public string? Nome { get; set; }

    [MaxLength(40)]
    public string? Telefone { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ConsultarContasQuitacaoHttpDto
{
    [MaxLength(100)]
    public string? Nome { get; set; }

    [MaxLength(40)]
    public string? Telefone { get; set; }

    [Range(1, int.MaxValue)]
    public int ClienteId { get; set; }

    public bool ClienteConfirmado { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class PrepararQuitacaoHttpDto
{
    [MaxLength(100)]
    public string? Nome { get; set; }

    [MaxLength(40)]
    public string? Telefone { get; set; }

    [Range(1, int.MaxValue)]
    public int ClienteId { get; set; }

    public bool ClienteConfirmado { get; set; }

    [Range(1, int.MaxValue)]
    public int ContaId { get; set; }

    [Range(typeof(decimal), "0.01", "9999999999.99",
        ParseLimitsInInvariantCulture = true)]
    public decimal ValorRecebido { get; set; }

    [Required]
    [EnumDataType(typeof(FormaPagamento))]
    public FormaPagamento? FormaPagamento { get; set; }

    // Declaração do operador de que o valor foi realmente recebido.
    // Não substitui a confirmação expressa da revisão final.
    public bool Recebido { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ConfirmarQuitacaoHttpDto
{
    public Guid QuitacaoId { get; set; }

    [Range(typeof(long), "1", "9223372036854775807")]
    public long Versao { get; set; }

    public bool Confirmado { get; set; }
}
