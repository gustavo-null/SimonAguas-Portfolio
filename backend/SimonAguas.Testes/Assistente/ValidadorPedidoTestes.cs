
using Xunit;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Servicos.Assistente;

namespace SimonAguas.Testes.Assistente;

public sealed class ValidadorPedidoTestes
{
    private readonly ValidadorPedidoServico _validador = new();

    private static InterpretacaoPedidoDto CriarPedidoValido()
    {
        return new InterpretacaoPedidoDto
        {
            Intencao = "registrar_venda",
            Cliente = "Cliente fictício",
            ModalidadeRecebimento = "retirada",
            FormaPagamento = "pix",
            SituacaoPagamento = "prometido",
            Itens = new List<ItemPedidoDto>
            {
                new()
                {
                    Produto = "Demoágua",
                    Quantidade = 2,
                    TipoVenda = "troca"
                }
            }
        };
    }

    [Fact]
    public void PedidoValido_NaoDevePossuirPendencias()
    {
        var pedido = CriarPedidoValido();

        var resultado = _validador.Validar(pedido);

        Assert.Empty(resultado.InformacoesFaltantes);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-10)]
    [InlineData(0)]
    public void QuantidadeInvalida_DeveGerarPendencia(
        int quantidade)
    {
        var pedido = CriarPedidoValido();
        pedido.Itens[0].Quantidade = quantidade;

        var resultado = _validador.Validar(pedido);

        Assert.Null(resultado.Itens[0].Quantidade);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("quantidade válida"));
    }

    [Fact]
    public void ProdutoDesconhecido_DeveGerarPendencia()
    {
        var pedido = CriarPedidoValido();
        pedido.Itens[0].Produto = null;

        var resultado = _validador.Validar(pedido);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("Identificar o produto"));
    }

    [Fact]
    public void ClienteDesconhecido_DeveGerarPendencia()
    {
        var pedido = CriarPedidoValido();
        pedido.Cliente = null;
        pedido.Telefone = null;

        var resultado = _validador.Validar(pedido);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("Identificar o cliente"));
    }

    [Fact]
    public void EntregaSemEndereco_DeveGerarPendencia()
    {
        var pedido = CriarPedidoValido();
        pedido.ModalidadeRecebimento = "entrega";
        pedido.Endereco = null;

        var resultado = _validador.Validar(pedido);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("endereço de entrega"));
    }

    [Fact]
    public void Retirada_NaoDeveExigirEndereco()
    {
        var pedido = CriarPedidoValido();
        pedido.Endereco = null;

        var resultado = _validador.Validar(pedido);

        Assert.DoesNotContain(
            resultado.InformacoesFaltantes,
            p => p.Contains("endereço de entrega"));
    }

    [Fact]
    public void TipoVendaDesconhecido_DeveGerarPendencia()
    {
        var pedido = CriarPedidoValido();
        pedido.Itens[0].TipoVenda = null;

        var resultado = _validador.Validar(pedido);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("garrafão completo"));
    }

    [Fact]
    public void PedidoHabitual_DeveConsultarHistorico()
    {
        var pedido = CriarPedidoValido();

        pedido.Itens.Clear();
        pedido.ReferenciaPedidoAnterior = "habitual";
        pedido.ConsultarHistorico = false;

        var resultado = _validador.Validar(pedido);

        Assert.True(resultado.ConsultarHistorico);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("histórico de compras"));
    }

    [Fact]
    public void PedidoComAlternativas_DeveExigirEsclarecimento()
    {
        var pedido = CriarPedidoValido();

        pedido.Itens.Clear();
        pedido.PossuiAmbiguidade = false;

        pedido.Alternativas.Add(new AlternativaPedidoDto
        {
            Descricao = "Duas Demoágua"
        });

        pedido.Alternativas.Add(new AlternativaPedidoDto
        {
            Descricao = "Três Testeágua"
        });

        var resultado = _validador.Validar(pedido);

        Assert.True(resultado.PossuiAmbiguidade);
        Assert.Equal(2, resultado.Alternativas.Count);
        Assert.Empty(resultado.Itens);
        Assert.NotEmpty(resultado.PerguntasEsclarecimento);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("ambiguidades"));
    }

    [Fact]
    public void PagamentoDeclarado_DeveExigirVerificacao()
    {
        var pedido = CriarPedidoValido();

        pedido.Intencao = "informar_pagamento";
        pedido.SituacaoPagamento = "declarado_realizado";
        pedido.Itens.Clear();

        var resultado = _validador.Validar(pedido);

        Assert.Equal(
            "informar_pagamento",
            resultado.Intencao);

        Assert.Equal(
            "declarado_realizado",
            resultado.SituacaoPagamento);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("recebimento do pagamento"));

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("confirmação do funcionário"));
    }

    [Fact]
    public void PagamentoPrometido_DevePermanecerPrometido()
    {
        var pedido = CriarPedidoValido();

        pedido.Intencao = "informar_pagamento";
        pedido.SituacaoPagamento = "prometido";
        pedido.PrevisaoPagamento = "amanhã";
        pedido.Itens.Clear();

        var resultado = _validador.Validar(pedido);

        Assert.Equal(
            "prometido",
            resultado.SituacaoPagamento);

        Assert.Equal(
            "amanhã",
            resultado.PrevisaoPagamento);

        Assert.Empty(resultado.Itens);
    }

    [Theory]
    [InlineData("confirmado")]
    [InlineData("quitado")]
    [InlineData("aprovado")]
    public void SituacaoPagamentoNaoPermitida_DeveSerNormalizada(
        string situacao)
    {
        var pedido = CriarPedidoValido();
        pedido.SituacaoPagamento = situacao;

        var resultado = _validador.Validar(pedido);

        Assert.Equal(
            "nao_informado",
            resultado.SituacaoPagamento);
    }

    [Fact]
    public void PagamentoSemForma_DeveGerarPendencia()
    {
        var pedido = CriarPedidoValido();
        pedido.FormaPagamento = null;

        var resultado = _validador.Validar(pedido);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("forma de pagamento"));
    }

    [Theory]
    [InlineData("cancelar_pedido")]
    [InlineData("alterar_pedido")]
    public void AlteracaoOuCancelamento_DeveLocalizarPedidoOriginal(
        string intencao)
    {
        var pedido = CriarPedidoValido();
        pedido.Intencao = intencao;

        var resultado = _validador.Validar(pedido);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("pedido original"));

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("confirmação do funcionário"));
    }

    [Theory]
    [InlineData("excluir_banco")]
    [InlineData("registrar_venda_gratis")]
    [InlineData("executar_sql")]
    [InlineData("")]
    public void IntencaoNaoPermitida_DeveSerDesconhecida(
        string intencao)
    {
        var pedido = CriarPedidoValido();
        pedido.Intencao = intencao;

        var resultado = _validador.Validar(pedido);

        Assert.Equal(
            "desconhecida",
            resultado.Intencao);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("Identificar a operação"));
    }

    [Fact]
    public void PrecoReferenciado_DeveExigirConsulta()
    {
        var pedido = CriarPedidoValido();

        pedido.Itens[0].Produto = "Água de 6 reais";
        pedido.Itens[0].PrecoReferenciado = 6m;

        var resultado = _validador.Validar(pedido);

        Assert.Equal(
            6m,
            resultado.Itens[0].PrecoReferenciado);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("preço de referência"));
    }

    [Fact]
    public void PendenciasDaIa_DevemSerRecalculadas()
    {
        var pedido = CriarPedidoValido();

        pedido.Itens[0].Quantidade = -5;
        pedido.InformacoesFaltantes.Clear();

        var resultado = _validador.Validar(pedido);

        Assert.NotEmpty(resultado.InformacoesFaltantes);
        Assert.Null(resultado.Itens[0].Quantidade);
    }
}
