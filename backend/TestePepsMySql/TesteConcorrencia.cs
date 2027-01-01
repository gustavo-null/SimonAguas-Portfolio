using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.ContasReceber;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;

internal static class TesteConcorrencia
{
    // Duas conexões independentes, liberadas juntas após abrir no banco isolado.
    private static async Task<T[]> Paralelo<T>(DbContextOptions<SimonAguasContexto> opcoes,
        Func<SimonAguasContexto,int,Task<T>> executar)
    {
        await using var a = new SimonAguasContexto(opcoes);
        await using var b = new SimonAguasContexto(opcoes);
        await Task.WhenAll(a.Database.OpenConnectionAsync(), b.Database.OpenConnectionAsync());
        var inicio = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<T> Disparar(SimonAguasContexto db, int i)
        {
            await inicio.Task;
            return await executar(db, i);
        }
        var primeira = Disparar(a, 0);
        var segunda = Disparar(b, 1);
        inicio.SetResult(true);
        return await Task.WhenAll(primeira, segunda);
    }

    private static void Checar(bool ok, string caso)
    {
        if (!ok) throw new InvalidOperationException(caso);
        Console.WriteLine("OK - " + caso);
    }

    public static async Task ExecutarAsync(DbContextOptions<SimonAguasContexto> opcoes)
    {
        await using var db = new SimonAguasContexto(opcoes);
        var cliente = new Cliente { Nome = "Concorrência", IdSincronizacao = Guid.NewGuid(), Ativo = true };
        db.Clientes.Add(cliente);
        await db.SaveChangesAsync();
        var produto = await db.Produtos.AsNoTracking().SingleAsync(p => p.Nome == "Testeágua");
        var dia = new DateTimeOffset(2026,12,31,12,0,0,TimeSpan.Zero);
        CriarVendaDto Venda(Guid chave, bool fiado) => new()
        {
            IdSincronizacao = chave, ClienteId = cliente.Id, DataVenda = dia,
            VaziosDevolvidos = 1, FormaPagamento = fiado ? null : FormaPagamento.Dinheiro,
            TipoPendencia = fiado ? TipoPendencia.Fiado : null,
            DataVencimento = fiado ? new DateOnly(2027,1,7) : null,
            Itens = [new() { ProdutoId = produto.Id, Modalidade = ModalidadeVenda.Troca, Quantidade = 1 }]
        };

        var chave = Guid.NewGuid();
        var repetidas = await Paralelo(opcoes, (ctx, _) => new VendaServico(ctx).RegistrarAsync(Venda(chave, false)));
        Checar(repetidas.All(r => r.Erro == null && r.Venda != null) &&
            repetidas.Count(r => r.JaExistia) == 1 && repetidas[0].Venda!.Id == repetidas[1].Venda!.Id,
            "Duas requisições da mesma venda geram um único registro");
        int id = repetidas[0].Venda!.Id;
        Checar(await db.Pagamentos.CountAsync(p => p.VendaId == id) == 1 &&
            await db.MovimentacoesEstoque.Where(m => m.ItemVenda != null && m.ItemVenda.VendaId == id)
                .SumAsync(m => m.Quantidade) == 1, "Uma cobrança e uma baixa de estoque");

        var fiados = await Paralelo(opcoes, (ctx, _) => new VendaServico(ctx).RegistrarAsync(Venda(Guid.NewGuid(), true)));
        Checar(fiados.Count(r => r.Venda != null) == 1 &&
            fiados.Count(r => r.Erro == "O cliente possui fiado em aberto.") == 1 &&
            await db.ContasReceber.CountAsync(c => c.Venda.ClienteId == cliente.Id) == 1,
            "Dois fiados simultâneos para o mesmo cliente deixam apenas um em aberto");
        var venda = fiados.Single(r => r.Venda != null).Venda!;
        var chaves = new[] { Guid.NewGuid(), Guid.NewGuid() };
        RegistrarPagamentoDto Pagamento(Guid guid, DateTimeOffset data) => new()
        {
            IdSincronizacao = guid, Valor = venda.ValorTotal, DataPagamento = data,
            FormaPagamento = FormaPagamento.Pix
        };
        var instante = dia.AddHours(1).AddTicks(1234567);
        var baixas = await Paralelo(opcoes, (ctx, i) => new ContaReceberServico(ctx)
            .RegistrarPagamentoAsync(venda.Id, Pagamento(chaves[i], instante)));
        Checar(baixas.Count(r => r.Pagamento != null) == 1 &&
            baixas.Count(r => r.Erro == "Esta dívida já foi quitada.") == 1,
            "Duas quitações simultâneas resultam em um único pagamento");
        var pago = await db.Pagamentos.AsNoTracking().SingleAsync(p => p.VendaId == venda.Id);
        var servico = new ContaReceberServico(db);
        var mesmo = await servico.RegistrarPagamentoAsync(venda.Id,
            Pagamento(pago.IdSincronizacao, instante.ToOffset(TimeSpan.FromHours(-3))));
        var outro = await servico.RegistrarPagamentoAsync(venda.Id,
            Pagamento(pago.IdSincronizacao, instante.AddDays(1)));
        Checar(mesmo.JaExistia && outro.Erro != null && outro.Pagamento == null &&
            await db.Pagamentos.Where(p => p.VendaId == venda.Id).SumAsync(p => p.Valor) == venda.ValorTotal,
            "Pagamento aceita o mesmo instante em outro fuso e recusa outra data");
    }
}
