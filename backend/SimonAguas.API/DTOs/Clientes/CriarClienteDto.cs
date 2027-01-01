using System.ComponentModel.DataAnnotations;

namespace SimonAguas.API.DTOs.Clientes;

public class CriarClienteDto
{
    [Required]
    [MaxLength(100)]
    public string Nome { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Telefone { get; set; }

    [MaxLength(250)]
    public string? Endereco { get; set; }

    [MaxLength(250)]
    public string? PontoReferencia { get; set; }

    public Guid? IdSincronizacao { get; set; }
}