using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.ContasReceber;
using SimonAguas.API.DTOs.Emprestimos;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class OperacoesPendentesAssistenteTestes
{
    private static ClienteConfirmadoDto Cliente() => new(3, "Luiza Fictícia", null, null);
    private static ContaReceberDto Conta() => new()
    {
        Id = 5, VendaId = 18, ClienteId = 3, NomeCliente = "Luiza Fictícia",
        SaldoPendente = 12m, ValorTotal = 12m, TipoPendencia = "PixPendente"
    };
    private static EmprestimoDto Emprestimo() => new(6, Guid.NewGuid(), 3, "Luiza Fictícia",
        null, 1, "Demoágua", 20, null, null, 2, 2, "lucas", new());
    private static InterpretacaoPedidoDto Pagamento() => new()
    {
        Intencao = "informar_pagamento", Cliente = "Luiza Fictícia", FormaPagamento = "pix",
        SituacaoPagamento = "declarado_realizado", ValorPagamentoInformado = 12m
    };
    private static InterpretacaoPedidoDto Devolucao() => new()
    {
        Intencao = "devolver_garrafao", Cliente = "Luiza Fictícia",
        SituacaoDevolucao = "declarado_realizado", MarcaDevolucao = "demoagua",
        QuantidadeDevolucao = 1
    };

    [Fact]
    public void QuitacaoIntegralValida() => Assert.Null(
        RegrasOperacoesPendentesAssistente.ConferirPagamento(Pagamento(), Cliente(), Conta(), 12m, FormaPagamento.Pix));

    [Theory]
    [InlineData(6)]
    [InlineData(13)]
    [InlineData(0)]
    [InlineData(-1)]
    public void ValorDiferenteDoSaldoBloqueado(int valor) => Assert.NotNull(
        RegrasOperacoesPendentesAssistente.ConferirPagamento(Pagamento(), Cliente(), Conta(), valor, FormaPagamento.Pix));

    [Theory]
    [InlineData("prometido")]
    [InlineData("nao_informado")]
    [InlineData("confirmado")]
    public void PagamentoNaoDeclaradoNaoGeraBaixa(string situacao)
    {
        var pedido = Pagamento();
        pedido.SituacaoPagamento = situacao;
        Assert.NotNull(RegrasOperacoesPendentesAssistente.ConferirPagamento(pedido, Cliente(), Conta(), 12m, FormaPagamento.Pix));
    }

    [Fact]
    public void MesmoValorNaoLiberaPagamentoParcialDeclarado()
    {
        var pedido = Pagamento();
        pedido.PagamentoParcialInformado = true;
        Assert.NotNull(RegrasOperacoesPendentesAssistente.ConferirPagamento(pedido, Cliente(), Conta(), 12m, FormaPagamento.Pix));
    }

    [Fact]
    public void ContaDeOutroClienteNaoPodeSerPaga()
    {
        var conta = Conta();
        conta.ClienteId = 9;
        Assert.NotNull(RegrasOperacoesPendentesAssistente.ConferirPagamento(Pagamento(), Cliente(), conta, 12m, FormaPagamento.Pix));
    }

    [Fact]
    public void ContaQuitadaNaoPodeSerPaga()
    {
        var conta = Conta();
        conta.SaldoPendente = 0;
        Assert.NotNull(RegrasOperacoesPendentesAssistente.ConferirPagamento(Pagamento(), Cliente(), conta, 12m, FormaPagamento.Pix));
    }

    [Fact]
    public void FormaDiferenteBloqueada() => Assert.NotNull(
        RegrasOperacoesPendentesAssistente.ConferirPagamento(Pagamento(), Cliente(), Conta(), 12m, FormaPagamento.Dinheiro));

    [Fact]
    public void ValorDeclaradoDivergenteBloqueado()
    {
        var pedido = Pagamento();
        pedido.ValorPagamentoInformado = 10m;
        Assert.NotNull(RegrasOperacoesPendentesAssistente.ConferirPagamento(pedido, Cliente(), Conta(), 12m, FormaPagamento.Pix));
    }

    [Fact]
    public void DevolucaoParcialDeGarrafaoPermitida() => Assert.Null(
        RegrasOperacoesPendentesAssistente.ConferirDevolucao(Devolucao(), Cliente(), Emprestimo(), 1));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(3)]
    public void DevolucaoForaDoSaldoBloqueada(int quantidade)
    {
        var pedido = Devolucao();
        pedido.QuantidadeDevolucao = null;
        Assert.NotNull(RegrasOperacoesPendentesAssistente.ConferirDevolucao(pedido, Cliente(), Emprestimo(), quantidade));
    }

    [Fact]
    public void MarcaDiferenteBloqueada()
    {
        var pedido = Devolucao();
        pedido.MarcaDevolucao = "Testeágua";
        Assert.NotNull(RegrasOperacoesPendentesAssistente.ConferirDevolucao(pedido, Cliente(), Emprestimo(), 1));
    }

    [Fact]
    public void PromessaDeDevolucaoBloqueada()
    {
        var pedido = Devolucao();
        pedido.SituacaoDevolucao = "prometido";
        Assert.NotNull(RegrasOperacoesPendentesAssistente.ConferirDevolucao(pedido, Cliente(), Emprestimo(), 1));
    }

    [Fact]
    public void QuantidadeDeclaradaDiferenteBloqueada() => Assert.NotNull(
        RegrasOperacoesPendentesAssistente.ConferirDevolucao(Devolucao(), Cliente(), Emprestimo(), 2));

    [Fact]
    public void EmprestimoDeOutroClienteBloqueado() => Assert.NotNull(
        RegrasOperacoesPendentesAssistente.ConferirDevolucao(Devolucao(), Cliente(), Emprestimo() with { ClienteId = 4 }, 1));

    [Theory]
    [InlineData("consultar_dividas")]
    [InlineData("consultar_garrafoes")]
    [InlineData("devolver_garrafao")]
    public void ValidadorReconheceNovasIntencoes(string intencao)
    {
        var pedido = new ValidadorPedidoServico().Validar(new()
        {
            Intencao = intencao, Cliente = "Luiza Fictícia"
        });
        Assert.Equal(intencao, pedido.Intencao);
        Assert.DoesNotContain(pedido.InformacoesFaltantes, p => p.Contains("forma de pagamento") || p.Contains("entrega ou retirada"));
    }

    [Theory]
    [InlineData("consultar_dividas")]
    [InlineData("consultar_garrafoes")]
    public void ConsultaNuncaAutorizaEscrita(string intencao)
    {
        var pedido = Pagamento();
        pedido.Intencao = intencao;
        Assert.NotNull(RegrasOperacoesPendentesAssistente.ConferirPagamento(pedido, Cliente(), Conta(), 12m, FormaPagamento.Pix));
        Assert.NotNull(RegrasOperacoesPendentesAssistente.ConferirDevolucao(pedido, Cliente(), Emprestimo(), 1));
    }

    [Fact]
    public void AmbiguidadeBloqueiaPagamento()
    {
        var pedido = Pagamento();
        pedido.PossuiAmbiguidade = true;
        Assert.NotNull(RegrasOperacoesPendentesAssistente.ConferirPagamento(pedido, Cliente(), Conta(), 12m, FormaPagamento.Pix));
    }

    [Fact]
    public void QuantidadeInvalidaNormalizadaComoAmbigua()
    {
        var pedido = Devolucao();
        pedido.QuantidadeDevolucao = -1;
        pedido = new ValidadorPedidoServico().Validar(pedido);
        Assert.True(pedido.PossuiAmbiguidade);
        Assert.Null(pedido.QuantidadeDevolucao);
    }
}
