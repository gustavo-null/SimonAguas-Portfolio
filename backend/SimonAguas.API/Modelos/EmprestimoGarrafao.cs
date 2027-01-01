using System.ComponentModel.DataAnnotations;

namespace SimonAguas.API.Modelos;

public sealed class EmprestimoGarrafao
{
    private EmprestimoGarrafao() { }

    public EmprestimoGarrafao(Guid chave, int clienteId, int produtoId, int quantidade,
        DateTime? dataEmprestimoUtc, Venda? venda = null)
    {
        if (chave == Guid.Empty) throw new ArgumentException("Informe a chave do empréstimo.");
        if (clienteId <= 0 || produtoId <= 0 || quantidade <= 0)
            throw new ArgumentException("Cliente, produto e quantidade devem ser positivos.");
        if (venda != null && venda.ClienteId != clienteId)
            throw new ArgumentException("O cliente deve ser o mesmo da venda.");
        if (dataEmprestimoUtc.HasValue && dataEmprestimoUtc.Value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Informe a data em UTC.");
        IdSincronizacao = chave;
        ClienteId = clienteId;
        ProdutoId = produtoId;
        Quantidade = Saldo = quantidade;
        DataEmprestimo = dataEmprestimoUtc;
        Venda = venda;
    }

    public int Id { get; private set; }
    public Guid IdSincronizacao { get; private set; }
    public int ClienteId { get; private set; }
    public Cliente Cliente { get; private set; } = null!;
    public int ProdutoId { get; private set; }
    public Produto Produto { get; private set; } = null!;
    public int? VendaId { get; private set; }
    public Venda? Venda { get; private set; }
    // Uma anotação em papel pode não ter a data original.
    public DateTime? DataEmprestimo { get; private set; }
    public int Quantidade { get; private set; }
    public int Saldo { get; private set; }
    [MaxLength(255)] public string? ResponsavelId { get; internal set; }
    [MaxLength(256)] public string? RegistradoPor { get; internal set; }
    private readonly List<DevolucaoGarrafao> _devolucoes = new();
    public IReadOnlyCollection<DevolucaoGarrafao> Devolucoes => _devolucoes.AsReadOnly();

    // O serviço deve consultar a chave antes de aplicar um reenvio offline.
    public DevolucaoGarrafao Devolver(Guid chave, int produtoId, int quantidade, DateTime dataUtc)
    {
        if (chave == Guid.Empty || _devolucoes.Any(d => d.IdSincronizacao == chave))
            throw new ArgumentException("Chave de devolução inválida ou repetida.");
        if (produtoId != ProdutoId)
            throw new ArgumentException("Devolva um garrafão da mesma marca.");
        if (quantidade <= 0 || quantidade > Saldo)
            throw new ArgumentException("Quantidade fora do saldo do empréstimo.");
        if (dataUtc.Kind != DateTimeKind.Utc || (DataEmprestimo.HasValue && dataUtc < DataEmprestimo.Value))
            throw new ArgumentException("Data de devolução inválida.");
        var registro = new DevolucaoGarrafao(this, chave, quantidade, dataUtc);
        _devolucoes.Add(registro);
        Saldo -= quantidade;
        return registro;
    }
}
