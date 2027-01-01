using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SimonAguas.API.DTOs.Assistente;

// Os dados são declarados pelo operador, sem inferir uma devolução pelo Gemini.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class BuscarClienteDevolucaoHttpDto
{
    [MaxLength(100)]
    public string? Nome { get; set; }

    [MaxLength(40)]
    public string? Telefone { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ConsultarEmprestimosDevolucaoHttpDto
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
public sealed class PrepararDevolucaoHttpDto
{
    [MaxLength(100)]
    public string? Nome { get; set; }

    [MaxLength(40)]
    public string? Telefone { get; set; }

    [Range(1, int.MaxValue)]
    public int ClienteId { get; set; }

    public bool ClienteConfirmado { get; set; }

    [Range(1, int.MaxValue)]
    public int EmprestimoId { get; set; }

    // Marca do garrafão efetivamente recebido, conferida pelo operador.
    [Range(1, int.MaxValue)]
    public int ProdutoId { get; set; }

    // Saldo apresentado na consulta, a ser comparado ao saldo atual no servidor.
    [Range(1, int.MaxValue)]
    public int SaldoConferido { get; set; }

    [Range(1, int.MaxValue)]
    public int Quantidade { get; set; }

    // Uma promessa de devolver não permite baixar o empréstimo.
    public bool Recebido { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ConfirmarDevolucaoHttpDto
{
    public Guid DevolucaoId { get; set; }

    [Range(typeof(long), "1", "9223372036854775807")]
    public long Versao { get; set; }

    public bool Confirmado { get; set; }
}
