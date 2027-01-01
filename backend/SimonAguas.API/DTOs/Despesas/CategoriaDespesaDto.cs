namespace SimonAguas.API.DTOs.Despesas;

public class CategoriaDespesaDto
{
    public int Id { get; set; }
    public Guid IdSincronizacao { get; set; }
    public string Nome { get; set; } = string.Empty;
    public bool Ativo { get; set; }
}