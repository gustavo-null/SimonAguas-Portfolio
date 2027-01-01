namespace SimonAguas.API.Modelos;

public class Cliente
{
    public int Id { get; set; }
    public Guid IdSincronizacao { get; set; }
    public string Nome { get; set; } = string.Empty;
    public string? Telefone { get; set; }
    public string? Endereco { get; set; }
    public string? PontoReferencia { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTime DataCadastro { get; set; } = DateTime.UtcNow;
}