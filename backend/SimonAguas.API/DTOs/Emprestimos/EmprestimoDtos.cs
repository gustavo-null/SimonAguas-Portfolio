namespace SimonAguas.API.DTOs.Emprestimos;

public sealed record AnotacaoDto(Guid IdSincronizacao, int ClienteId, int ProdutoId,
    int Quantidade, DateOnly? DataEmprestimo = null);

public sealed record DevolverDto(Guid IdSincronizacao, int ProdutoId, int Quantidade,
    DateTimeOffset? DataDevolucao = null);

public sealed record HistoricoDevolucaoDto(int Id, Guid IdSincronizacao, int Quantidade,
    DateTime DataDevolucao, string? RegistradoPor);

public sealed record EmprestimoDto(int Id, Guid IdSincronizacao, int ClienteId,
    string NomeCliente, string? Telefone, int ProdutoId, string NomeProduto, int? VendaId,
    DateOnly? DataEmprestimo, int? DiasEmprestado, int Quantidade, int Saldo,
    string? RegistradoPor, List<HistoricoDevolucaoDto> Devolucoes)
{
    public int QuantidadeDevolvida => Quantidade - Saldo;
    public bool Encerrado => Saldo == 0;
}

public sealed record ResultadoEmprestimo(int Codigo, int? EmprestimoId = null,
    string? Erro = null);
