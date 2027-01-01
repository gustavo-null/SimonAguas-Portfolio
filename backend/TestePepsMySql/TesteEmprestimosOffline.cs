using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Controllers;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Emprestimos;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;

internal static class TesteEmprestimosOffline
{
    public static async Task ExecutarAsync(DbContextOptions<SimonAguasContexto> opcoes)
    {
        await using var leitura = new SimonAguasContexto(opcoes);
        var cliente = await leitura.Clientes.Select(c => c.Id).FirstAsync();
        var marca = await leitura.Produtos.Where(p => p.Nome == "Demoágua").Select(p => p.Id).SingleAsync();
        var outra = await leitura.Produtos.Where(p => p.Id != marca).Select(p => p.Id).FirstAsync();
        var chave = Guid.NewGuid();
        var dia = DateTimeOffset.UtcNow.AddDays(-3);
        var baixa = new DevolucaoOfflineDto(Guid.NewGuid(), cliente, marca, 1, 3,
            dia.AddDays(1), VendaIdSincronizacao: chave);

        async Task Enviar(string caso, int status, Func<SincronizacaoEmprestimosController, Task<IActionResult>> enviar)
        {
            await using var db = new SimonAguasContexto(opcoes);
            var r = await enviar(new SincronizacaoEmprestimosController(db, new EmprestimoServico(db)));
            if ((r as ObjectResult)?.StatusCode != status)
                throw new InvalidOperationException(caso + " - código inesperado: " + (r as ObjectResult)?.StatusCode);
            Console.WriteLine($"OK - {caso} ({status})");
        }

        async Task ConferirCarga(int saldo)
        {
            await using var db = new SimonAguasContexto(opcoes);
            var api = new SincronizacaoController(db, new VendaServico(db), new ContaReceberServico(db));
            var resposta = (OkObjectResult)await api.ObterDados(CancellationToken.None);
            var dados = JsonSerializer.SerializeToElement(resposta.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var itens = dados.GetProperty("emprestimos").EnumerateArray()
                .Where(e => e.GetProperty("vendaIdSincronizacao").GetString() == chave.ToString()).ToList();
            if (saldo == 0 ? itens.Count != 0 : itens.Count != 1 ||
                itens[0].GetProperty("saldo").GetInt32() != saldo ||
                itens[0].GetProperty("idSincronizacao").GetGuid() == Guid.Empty)
                throw new InvalidOperationException("Carga de empréstimos incorreta.");
            Console.WriteLine($"OK - Carga offline conferida para saldo {saldo}");
        }

        await Enviar("Devolução aguarda a venda", 409, c => c.Devolver(baixa));
        await using (var db = new SimonAguasContexto(opcoes))
        {
            var api = new SincronizacaoController(db, new VendaServico(db), new ContaReceberServico(db));
            var r = await api.SincronizarVenda(new CriarVendaDto
            {
                ClienteId = cliente, IdSincronizacao = chave, DataVenda = dia, Entrega = true,
                FormaPagamento = FormaPagamento.Dinheiro, VaziosDevolvidos = 0,
                Itens = [new() { ProdutoId = marca, Quantidade = 3,
                    PrecoUnitarioEsperado = 6m, Modalidade = ModalidadeVenda.Troca }]
            });
            if ((r as ObjectResult)?.StatusCode != 201) throw new InvalidOperationException("Venda offline não registrada.");
        }
        await ConferirCarga(3);
        await Enviar("Marca divergente", 409, c => c.Devolver(baixa with { ProdutoId = outra }));
        await Enviar("Baixa pela chave da venda", 201, c => c.Devolver(baixa));
        await Enviar("Reenvio da baixa", 200, c => c.Devolver(baixa));
        await Enviar("Outra data com mesma chave", 409,
            c => c.Devolver(baixa with { DataDevolucao = dia.AddHours(25) }));
        await Enviar("Outro aparelho com saldo antigo", 409,
            c => c.Devolver(baixa with { IdSincronizacao = Guid.NewGuid() }));
        await ConferirCarga(2);
        var e = await leitura.EmprestimosGarrafao.AsNoTracking().SingleAsync(x => x.Venda != null &&
            x.Venda.IdSincronizacao == chave && x.ProdutoId == marca);
        var fim = baixa with { IdSincronizacao = Guid.NewGuid(), Quantidade = 2, SaldoEsperado = 2,
            VendaIdSincronizacao = null, EmprestimoIdSincronizacao = e.IdSincronizacao, DataDevolucao = dia.AddDays(2) };
        await Enviar("Devolução final pela chave do empréstimo", 201, c => c.Devolver(fim));
        await Enviar("Reenvio após encerramento", 200, c => c.Devolver(fim));
        await ConferirCarga(0);
        if (await leitura.DevolucoesGarrafao.CountAsync(x => x.EmprestimoId == e.Id) != 2)
            throw new InvalidOperationException("Histórico duplicado.");

        var papel = new AnotacaoDto(Guid.NewGuid(), cliente, marca, 1);
        var devolver = fim with { IdSincronizacao = Guid.NewGuid(), EmprestimoIdSincronizacao = papel.IdSincronizacao,
            Quantidade = 1, SaldoEsperado = 1 };
        await Enviar("Devolução aguarda anotação", 409, c => c.Devolver(devolver));
        await Enviar("Anotação offline", 201, c => c.Anotar(papel));
        await Enviar("Reenvio da anotação", 200, c => c.Anotar(papel));
        await Enviar("Baixa da anotação", 201, c => c.Devolver(devolver));
    }
}
