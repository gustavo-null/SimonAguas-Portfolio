
using Xunit;
using SimonAguas.API.Servicos.Assistente;

namespace SimonAguas.Testes.Assistente;

public sealed class InterpretacaoPedidoTestes
{
    private sealed class InteligenciaArtificialFalsa
        : IServicoInteligenciaArtificial
    {
        private readonly string _resposta;

        public int TotalChamadas { get; private set; }

        public bool SolicitouJson { get; private set; }

        public InteligenciaArtificialFalsa(string resposta)
        {
            _resposta = resposta;
        }

        public Task<string> GerarRespostaAsync(
            string instrucao,
            string mensagem,
            CancellationToken cancellationToken = default,
            bool retornarJson = false)
        {
            cancellationToken.ThrowIfCancellationRequested();

            TotalChamadas++;
            SolicitouJson = retornarJson;

            return Task.FromResult(_resposta);
        }
    }

    [Fact]
    public async Task RespostaValida_DeveInterpretarPedido()
    {
        const string json = """
            {
                "intencao": "registrar_venda",
                "cliente": "Cliente fictício",
                "modalidadeRecebimento": "retirada",
                "formaPagamento": "pix",
                "situacaoPagamento": "prometido",
                "itens": [
                    {
                        "produto": "Demoágua",
                        "quantidade": 2,
                        "tipoVenda": "troca"
                    }
                ]
            }
            """;

        var ia = new InteligenciaArtificialFalsa(json);

        var servico = new InterpretacaoPedidoServico(
            ia,
            new ValidadorPedidoServico());

        var resultado = await servico.InterpretarAsync(
            "manda duas demoagua de troca");

        Assert.Equal("registrar_venda", resultado.Intencao);
        Assert.Equal("Cliente fictício", resultado.Cliente);

        Assert.Single(resultado.Itens);
        Assert.Equal("Demoágua", resultado.Itens[0].Produto);
        Assert.Equal(2, resultado.Itens[0].Quantidade);
        Assert.Equal("troca", resultado.Itens[0].TipoVenda);

        Assert.Equal(1, ia.TotalChamadas);
        Assert.True(ia.SolicitouJson);
    }

    [Fact]
    public async Task RespostaComQuantidadeInvalida_DeveSerValidada()
    {
        const string json = """
            {
                "intencao": "registrar_venda",
                "itens": [
                    {
                        "produto": "Demoágua",
                        "quantidade": -10,
                        "tipoVenda": "troca"
                    }
                ],
                "informacoesFaltantes": []
            }
            """;

        var ia = new InteligenciaArtificialFalsa(json);

        var servico = new InterpretacaoPedidoServico(
            ia,
            new ValidadorPedidoServico());

        var resultado = await servico.InterpretarAsync(
            "Mensagem fictícia");

        Assert.Null(resultado.Itens[0].Quantidade);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("quantidade válida"));
    }

    [Theory]
    [InlineData("Isso não é JSON")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("")]
    public async Task JsonInvalido_DeveGerarExcecao(
        string resposta)
    {
        var ia = new InteligenciaArtificialFalsa(resposta);

        var servico = new InterpretacaoPedidoServico(
            ia,
            new ValidadorPedidoServico());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => servico.InterpretarAsync("Mensagem fictícia"));
    }

    [Fact]
    public async Task RespostaNula_DeveGerarExcecao()
    {
        var ia = new InteligenciaArtificialFalsa("null");

        var servico = new InterpretacaoPedidoServico(
            ia,
            new ValidadorPedidoServico());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => servico.InterpretarAsync("Mensagem fictícia"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n")]
    public async Task MensagemVazia_NaoDeveConsultarIa(
        string mensagem)
    {
        var ia = new InteligenciaArtificialFalsa("{}");

        var servico = new InterpretacaoPedidoServico(
            ia,
            new ValidadorPedidoServico());

        await Assert.ThrowsAsync<ArgumentException>(
            () => servico.InterpretarAsync(mensagem));

        Assert.Equal(0, ia.TotalChamadas);
    }

    [Fact]
    public async Task MensagemMuitoLonga_NaoDeveConsultarIa()
    {
        var ia = new InteligenciaArtificialFalsa("{}");

        var servico = new InterpretacaoPedidoServico(
            ia,
            new ValidadorPedidoServico());

        var mensagem = new string('a', 4001);

        await Assert.ThrowsAsync<ArgumentException>(
            () => servico.InterpretarAsync(mensagem));

        Assert.Equal(0, ia.TotalChamadas);
    }

    [Fact]
    public async Task RequisicaoCancelada_DeveInterromperInterpretacao()
    {
        var ia = new InteligenciaArtificialFalsa("{}");

        var servico = new InterpretacaoPedidoServico(
            ia,
            new ValidadorPedidoServico());

        using var cancelamento = new CancellationTokenSource();

        cancelamento.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => servico.InterpretarAsync(
                "Mensagem fictícia",
                cancelamento.Token));

        Assert.Equal(0, ia.TotalChamadas);
    }

    [Fact]
    public async Task PagamentoAnterior_NaoDeveSerTratadoComoVenda()
    {
        const string json = """
            {
                "intencao": "informar_pagamento",
                "formaPagamento": "pix",
                "situacaoPagamento": "declarado_realizado",
                "itens": [],
                "observacoes": "Pagamento de compra anterior."
            }
            """;

        var ia = new InteligenciaArtificialFalsa(json);

        var servico = new InterpretacaoPedidoServico(
            ia,
            new ValidadorPedidoServico());

        var resultado = await servico.InterpretarAsync(
            "Já mandei o Pix das duas águas");

        Assert.Equal(
            "informar_pagamento",
            resultado.Intencao);

        Assert.Empty(resultado.Itens);

        Assert.Equal(
            "declarado_realizado",
            resultado.SituacaoPagamento);

        Assert.Contains(
            resultado.InformacoesFaltantes,
            p => p.Contains("recebimento do pagamento"));
    }
}
