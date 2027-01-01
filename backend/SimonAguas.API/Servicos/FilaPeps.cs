namespace SimonAguas.API.Servicos;

// Uma fila por produto, compartilhada pelos itens da mesma venda.
// As quantidades são consumidas em blocos, sem criar um objeto por garrafão.
internal sealed class FilaPeps
{
    internal readonly record struct Entrada(
        int Id, DateTime Data, int Quantidade, decimal? Custo);

    internal readonly record struct Faixa(int Quantidade, decimal? Custo);

    private readonly Queue<Faixa> _lotes = new();
    private Faixa _atual;

    public FilaPeps(
        IEnumerable<Entrada> entradas,
        IEnumerable<(decimal? Custo, long Quantidade)> saidas,
        DateTime dataVenda)
    {
        // Reservar as unidades de todas as vendas já gravadas, inclusive
        // quando chega uma venda atrasada. Nunca recalcular uma venda antiga.
        var baixas = new Dictionary<decimal, long>();
        long semLote = 0;
        foreach (var (custo, quantidade) in saidas)
        {
            if (custo is decimal valor)
                baixas[valor] = baixas.GetValueOrDefault(valor) + quantidade;
            else
                semLote += quantidade;
        }

        foreach (var entrada in entradas.OrderBy(e => e.Data).ThenBy(e => e.Id))
        {
            var saldo = entrada.Quantidade;
            if (entrada.Custo is decimal custo && baixas.TryGetValue(custo, out var baixa))
            {
                int usadas = (int)Math.Min(baixa, saldo);
                baixas[custo] -= usadas;
                saldo -= usadas;
            }

            // Não usar uma compra futura para calcular o custo desta venda.
            if (saldo > 0 && entrada.Data <= dataVenda)
                _lotes.Enqueue(new Faixa(saldo, entrada.Custo));
        }

        // Saídas sem entrada correspondente também reduzem o saldo.
        // Fazemos a baixa depois de preservar as saídas de custo conhecido.
        semLote += baixas.Values.Sum();
        while (semLote > 0 && Disponivel())
        {
            int usadas = (int)Math.Min(semLote, _atual.Quantidade);
            _atual = new Faixa(_atual.Quantidade - usadas, _atual.Custo);
            semLote -= usadas;
        }
    }

    private bool Disponivel()
    {
        return _atual.Quantidade > 0 || _lotes.TryDequeue(out _atual);
    }

    public List<Faixa> Retirar(int quantidade)
    {
        if (quantidade <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantidade));

        var partes = new List<Faixa>();
        while (quantidade > 0)
        {
            // Sem cobertura, o relatório já sabe indicar custo incompleto.
            bool temLote = Disponivel();
            decimal? custo = temLote ? _atual.Custo : null;
            int unidades = temLote ? Math.Min(quantidade, _atual.Quantidade) : quantidade;

            if (partes.Count > 0 && partes[^1].Custo == custo)
                partes[^1] = new Faixa(partes[^1].Quantidade + unidades, custo);
            else
                partes.Add(new Faixa(unidades, custo));

            if (temLote)
                _atual = new Faixa(_atual.Quantidade - unidades, custo);
            quantidade -= unidades;
        }

        return partes;
    }
}
