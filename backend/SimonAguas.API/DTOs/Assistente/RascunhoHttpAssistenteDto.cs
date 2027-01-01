using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.DTOs.Assistente;

// Contratos explícitos de entrada: não aceitam o pedido interpretado,
// cliente confirmado, total calculado nem registros comerciais do navegador.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AbrirRascunhoHttpDto
{
    public Guid InterpretacaoId { get; set; }
}

public abstract class AlteracaoRascunhoHttpDto
{
    [Range(typeof(long), "0", "9223372036854775807")]
    public long Versao { get; set; } = -1;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class BuscarClienteHttpDto : AlteracaoRascunhoHttpDto
{
    public Guid RascunhoId { get; set; }
    [MaxLength(100)] public string? Nome { get; set; }
    [MaxLength(40)] public string? Telefone { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ConfirmarClienteHttpDto : AlteracaoRascunhoHttpDto
{
    public Guid RascunhoId { get; set; }
    [Range(1, int.MaxValue)] public int ClienteId { get; set; }
    public bool Confirmado { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RevisarCadastroHttpDto : AlteracaoRascunhoHttpDto
{
    public Guid RascunhoId { get; set; }
    [MaxLength(100)] public string? Nome { get; set; }
    [MaxLength(40)] public string? Telefone { get; set; }
    [MaxLength(250)] public string? Endereco { get; set; }
    [MaxLength(250)] public string? PontoReferencia { get; set; }
    public bool? Entrega { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class EditarRascunhoHttpDto : AlteracaoRascunhoHttpDto
{
    public bool? Entrega { get; set; }
    public bool RecebimentoConfirmado { get; set; }
    [MaxLength(250)] public string? Endereco { get; set; }
    [Required, MaxLength(50)] public List<ItemRascunhoHttpDto?>? Itens { get; set; }
    public PagamentoRascunho? Pagamento { get; set; }
    public decimal? ValorRecebidoConfirmado { get; set; }
    public DateOnly? Vencimento { get; set; }
    public int? VaziosDevolvidos { get; set; }
    [MaxLength(50)] public List<VaziosRascunhoHttpDto?>? VaziosPorProduto { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ItemRascunhoHttpDto
{
    public int? ProdutoId { get; set; }
    public int? Quantidade { get; set; }
    public ModalidadeVenda? Modalidade { get; set; }
    public decimal? PrecoNegociado { get; set; }
    // Só é aceito como confirmação se corresponder ao preço recalculado.
    public decimal? PrecoExibidoConfirmado { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class VaziosRascunhoHttpDto
{
    public int ProdutoId { get; set; }
    public int Quantidade { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CadastrarClienteHttpDto : AlteracaoRascunhoHttpDto
{
    public Guid RascunhoId { get; set; }
    public bool Confirmado { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RegistrarVendaHttpDto : AlteracaoRascunhoHttpDto
{
    public Guid RascunhoId { get; set; }
    public bool Confirmado { get; set; }
}