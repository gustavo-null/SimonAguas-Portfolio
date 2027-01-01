using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos;

public static class EmprestimosDaVenda
{
    public static (Dictionary<int, int> Pendentes, string? Erro) Calcular(CriarVendaDto dto)
    {
        if (dto.Itens == null || dto.Itens.Count == 0 ||
            dto.Itens.Any(i => i == null || i.Quantidade <= 0 || !Enum.IsDefined(i.Modalidade)))
            return (new(), "Itens inválidos.");

        var trocas = dto.Itens.Where(i => i.Modalidade == ModalidadeVenda.Troca)
            .GroupBy(i => i.ProdutoId)
            .ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Quantidade));
        long total = trocas.Values.Sum();
        if (dto.VaziosDevolvidos < 0 || dto.VaziosDevolvidos > total ||
            trocas.Values.Any(q => q > int.MaxValue))
            return (new(), "Confira a quantidade de vazios. Só as trocas contam.");

        var recebidos = new Dictionary<int, int>();
        if (dto.VaziosPorProduto is { } detalhes)
        {
            foreach (var d in detalhes)
            {
                if (d == null || !trocas.TryGetValue(d.ProdutoId, out var limite) ||
                    d.Quantidade < 0 || d.Quantidade > limite ||
                    !recebidos.TryAdd(d.ProdutoId, d.Quantidade))
                    return (new(), "Marca repetida, fora da troca ou quantidade de vazios inválida.");
            }
            if (recebidos.Values.Sum(q => (long)q) != dto.VaziosDevolvidos)
                return (new(), "Os vazios por marca não conferem com o total.");
        }
        else if (dto.VaziosDevolvidos == total)
            return (new(), null);
        else if (dto.VaziosDevolvidos > 0)
        {
            if (trocas.Count != 1)
                return (new(), "Informe em vaziosPorProduto quantos vazios de cada marca voltaram.");
            recebidos.Add(trocas.Keys.Single(), dto.VaziosDevolvidos);
        }

        var pendentes = new Dictionary<int, int>();
        foreach (var (produto, quantidade) in trocas)
        {
            int faltam = (int)quantidade - recebidos.GetValueOrDefault(produto);
            if (faltam > 0) pendentes.Add(produto, faltam);
        }
        return (pendentes, null);
    }
}
