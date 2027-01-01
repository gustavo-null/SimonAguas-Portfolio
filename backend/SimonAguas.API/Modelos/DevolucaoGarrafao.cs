using System.ComponentModel.DataAnnotations;

namespace SimonAguas.API.Modelos;

public sealed class DevolucaoGarrafao
{
    private DevolucaoGarrafao() { }

    internal DevolucaoGarrafao(EmprestimoGarrafao emprestimo, Guid chave, int quantidade, DateTime dataUtc)
    {
        Emprestimo = emprestimo;
        IdSincronizacao = chave;
        Quantidade = quantidade;
        DataDevolucao = dataUtc;
    }

    public int Id { get; private set; }
    public Guid IdSincronizacao { get; private set; }
    public int EmprestimoId { get; private set; }
    public EmprestimoGarrafao Emprestimo { get; private set; } = null!;
    public int Quantidade { get; private set; }
    public DateTime DataDevolucao { get; private set; }
    [MaxLength(255)] public string? ResponsavelId { get; internal set; }
    [MaxLength(256)] public string? RegistradoPor { get; internal set; }
}
