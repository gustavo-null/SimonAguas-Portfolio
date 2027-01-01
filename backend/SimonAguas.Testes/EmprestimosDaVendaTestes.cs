using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using Xunit;

namespace SimonAguas.Testes;

public class EmprestimosDaVendaTestes
{
    private static CriarItemVendaDto Troca(int id, int q) =>
        new() { ProdutoId = id, Quantidade = q, Modalidade = ModalidadeVenda.Troca };

    [Theory]
    [InlineData(0, 3)]
    [InlineData(2, 1)]
    [InlineData(3, 0)]
    public void AgrupaMesmaMarca(int vazios, int esperado)
    {
        var r = EmprestimosDaVenda.Calcular(new CriarVendaDto
            { Itens = [Troca(1, 1), Troca(1, 2)], VaziosDevolvidos = vazios });
        Assert.Null(r.Erro);
        Assert.Equal(esperado, r.Pendentes.Values.Sum());
        if (esperado == 0) Assert.Empty(r.Pendentes);
        else Assert.Equal(esperado, r.Pendentes[1]);
    }

    [Fact]
    public void CompletoNaoGeraEmprestimo()
    {
        var dto = new CriarVendaDto { Itens = [new() { ProdutoId = 1, Quantidade = 2,
            Modalidade = ModalidadeVenda.GarrafaoCompleto }] };
        var r = EmprestimosDaVenda.Calcular(dto);
        Assert.Null(r.Erro);
        Assert.Empty(r.Pendentes);
        dto.VaziosDevolvidos = 1;
        Assert.NotNull(EmprestimosDaVenda.Calcular(dto).Erro);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(3, 0)]
    public void MistaSemAmbiguidade(int vazios, int esperado)
    {
        var r = EmprestimosDaVenda.Calcular(new CriarVendaDto
            { Itens = [Troca(1, 1), Troca(2, 2)], VaziosDevolvidos = vazios });
        Assert.Null(r.Erro);
        Assert.Equal(esperado, r.Pendentes.Values.Sum());
    }

    [Fact]
    public void MistaParcialExigeDetalhe()
    {
        var dto = new CriarVendaDto { Itens = [Troca(1, 1), Troca(2, 2)], VaziosDevolvidos = 1 };
        Assert.NotNull(EmprestimosDaVenda.Calcular(dto).Erro);
        dto.VaziosPorProduto = [new() { ProdutoId = 2, Quantidade = 1 }];
        var r = EmprestimosDaVenda.Calcular(dto);
        Assert.Null(r.Erro);
        Assert.Equal(1, r.Pendentes[1]);
        Assert.Equal(1, r.Pendentes[2]);
    }

    [Theory]
    [InlineData(3, 1, 1)]
    [InlineData(1, 2, 2)]
    [InlineData(2, 1, 2)]
    [InlineData(2, -1, 0)]
    public void RecusaDetalhesInvalidos(int produto, int quantidade, int total)
    {
        var dto = new CriarVendaDto { Itens = [Troca(1, 1), Troca(2, 2)], VaziosDevolvidos = total,
            VaziosPorProduto = [new() { ProdutoId = produto, Quantidade = quantidade }] };
        Assert.NotNull(EmprestimosDaVenda.Calcular(dto).Erro);
    }

    [Fact]
    public void RecusaMarcaRepetida()
    {
        var dto = new CriarVendaDto { Itens = [Troca(2, 2)], VaziosDevolvidos = 2,
            VaziosPorProduto = [new() { ProdutoId = 2, Quantidade = 1 },
                new() { ProdutoId = 2, Quantidade = 1 }] };
        Assert.NotNull(EmprestimosDaVenda.Calcular(dto).Erro);
    }
}
