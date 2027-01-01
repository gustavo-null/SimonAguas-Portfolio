using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using Xunit;

namespace SimonAguas.Testes;

public sealed class ResponsavelTestes
{
    private sealed class Sessao : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }

        public void Entrar(string nome)
        {
            Claim[] dados =
            [
                new(ClaimTypes.NameIdentifier, "id-" + nome),
                new(ClaimTypes.Name, nome)
            ];
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(dados, "Teste"))
            };
        }
    }

    private static SimonAguasContexto Criar(Sessao sessao) =>
        new(new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new ResponsavelInterceptor(sessao)).Options);

    [Fact]
    public async Task VendaEQuitacaoPodemTerResponsaveisDiferentes()
    {
        var sessao = new Sessao();
        sessao.Entrar("rafael");
        await using var db = Criar(sessao);
        var venda = new Venda
        {
            Cliente = new Cliente { Nome = "Teste" },
            ValorTotal = 15m, IdSincronizacao = Guid.NewGuid()
        };
        db.Vendas.Add(venda);
        await db.SaveChangesAsync();

        sessao.Entrar("marina");
        db.Pagamentos.Add(new Pagamento
        {
            Venda = venda, Valor = 15m, IdSincronizacao = Guid.NewGuid(),
            FormaPagamento = FormaPagamento.Pix
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var salva = await db.Vendas.Include(v => v.Cliente).Include(v => v.Pagamentos).SingleAsync();
        var dto = VendaServico.ConverterParaDto(salva);
        Assert.Equal("rafael", dto.RegistradoPor);
        Assert.Equal("marina", dto.PagamentoRegistradoPor);
        Assert.Equal("id-rafael", salva.ResponsavelId);
        Assert.Equal("id-marina", Assert.Single(salva.Pagamentos).ResponsavelId);
    }

    [Fact]
    public void EntradaEDespesaVinculadaRecebemMesmoResponsavel()
    {
        var sessao = new Sessao();
        sessao.Entrar("lucas");
        using var db = Criar(sessao);
        var entrada = new MovimentacaoEstoque
        {
            IdSincronizacao = Guid.NewGuid(), Quantidade = 2, CustoUnitario = 13m,
            Tipo = TipoMovimentacao.Entrada, ProdutoId = 2,
            Despesa = new Despesa { IdSincronizacao = Guid.NewGuid(), Valor = 26m, CategoriaDespesaId = 1 }
        };
        db.MovimentacoesEstoque.Add(entrada);
        db.SaveChanges();
        db.ChangeTracker.Clear();
        var salva = db.MovimentacoesEstoque.Include(m => m.Despesa).Single();
        Assert.Equal("lucas", salva.RegistradoPor);
        Assert.Equal("lucas", salva.Despesa?.RegistradoPor);
    }

    [Fact]
    public async Task AlterarOutroCampoNaoTrocaAutorOriginal()
    {
        var sessao = new Sessao();
        sessao.Entrar("marina");
        await using var db = Criar(sessao);
        var despesa = new Despesa { IdSincronizacao = Guid.NewGuid(), Valor = 12m, CategoriaDespesaId = 2 };
        db.Despesas.Add(despesa);
        await db.SaveChangesAsync();
        sessao.Entrar("rafael");
        despesa.Descricao = "Manutenção";
        db.Entry(despesa).Property(d => d.RegistradoPor).CurrentValue = "rafael";
        db.Entry(despesa).Property(d => d.ResponsavelId).CurrentValue = "id-rafael";
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var salva = await db.Despesas.SingleAsync();
        Assert.Equal("Manutenção", salva.Descricao);
        Assert.Equal("marina", salva.RegistradoPor);
        Assert.Equal("id-marina", salva.ResponsavelId);
    }

    [Fact]
    public async Task SemSessaoNaoGravaOperacao()
    {
        await using var db = Criar(new Sessao());
        db.Despesas.Add(new Despesa { Valor = 5m, CategoriaDespesaId = 1 });
        var erro = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Equal("Operação sem responsável autenticado.", erro.Message);
        Assert.False(await db.Despesas.AnyAsync());
    }
}
