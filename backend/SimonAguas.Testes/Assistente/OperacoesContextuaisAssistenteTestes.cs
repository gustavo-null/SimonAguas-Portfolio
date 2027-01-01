using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class OperacoesContextuaisAssistenteTestes
{
    private sealed class IaFalsa(string resposta) : IServicoInteligenciaArtificial
    {
        public Task<string> GerarRespostaAsync(string instrucao, string mensagem,
            CancellationToken cancellationToken = default, bool retornarJson = false)
        {
            Assert.True(retornarJson);
            Assert.Contains("quitacao", instrucao);
            Assert.Contains("devolucao", instrucao);
            return Task.FromResult(resposta);
        }
    }

    [Theory]
    [InlineData("Rua das Flores, 85", "rua das flores, 85", true)]
    [InlineData(" Rua  das Flores, 85 ", "Rua das Flores, 85", true)]
    [InlineData("Rua das Flores, 85", "Rua das Flores, 86", false)]
    [InlineData("Rua das Flores, 85 Casa 1", "Rua das Flores, 85 Casa 2", false)]
    [InlineData("Rua São João", "Rua Sao João", false)]
    [InlineData(null, "", false)]
    public void ComparaEnderecoSemConfundirNumerosEComplementos(
        string? primeiro, string? segundo, bool esperado) =>
        Assert.Equal(esperado, MontagemRascunhoVendaServico.EnderecosEquivalentes(primeiro, segundo));

    private static Task<ResultadoContextualAssistente> Interpretar(string resposta) =>
        new ConversaContextualAssistenteServico(new IaFalsa(resposta)).InterpretarAsync(
            new PreviaContextualAssistente("Cliente: [CLIENTE_01]",
                [new DadoProtegidoAssistente("[CLIENTE_01]", "CLIENTE", "João Teste")]));

    [Fact]
    public async Task QuitacaoRestauraSomenteIdentificadorLocalEValorDeclarado()
    {
        var r = await Interpretar("""
            {"tipo":"quitacao","resposta":"Paguei.","pedido":{"intencao":"informar_pagamento",
             "cliente":"[CLIENTE_01]","telefone":"inventado","formaPagamento":"pix",
             "valorPagamentoInformado":12,"itens":[],"alternativas":[]}}
            """);
        Assert.Equal("quitacao", r.Tipo);
        Assert.Equal("João Teste", r.Pedido!.Cliente);
        Assert.Null(r.Pedido.Telefone);
        Assert.Equal(12m, r.Pedido.ValorPagamentoInformado);
        Assert.Equal("pix", r.Pedido.FormaPagamento);
        Assert.Empty(r.Pedido.Itens);
        Assert.Null(r.Pedido.SituacaoPagamento);
    }

    [Fact]
    public async Task DevolucaoSomenteSugereMarcaEQuantidade()
    {
        var r = await Interpretar("""
            {"tipo":"devolucao","pedido":{"intencao":"devolver_garrafao","cliente":"Nome inventado",
             "marcaDevolucao":"Demoágua","quantidadeDevolucao":1,"situacaoDevolucao":"declarado_realizado",
             "itens":[],"alternativas":[]}}
            """);
        Assert.Equal("devolucao", r.Tipo);
        Assert.Null(r.Pedido!.Cliente);
        Assert.Equal("Demoágua", r.Pedido.MarcaDevolucao);
        Assert.Equal(1, r.Pedido.QuantidadeDevolucao);
        Assert.Null(r.Pedido.SituacaoDevolucao);
    }

    [Theory]
    [InlineData("""{"tipo":"quitacao","pedido":{"intencao":"informar_pagamento","pagamentoParcialInformado":true}}""")]
    [InlineData("""{"tipo":"quitacao","pedido":{"intencao":"informar_pagamento","situacaoPagamento":"prometido"}}""")]
    [InlineData("""{"tipo":"devolucao","pedido":{"intencao":"devolver_garrafao","situacaoDevolucao":"prometido"}}""")]
    [InlineData("""{"tipo":"devolucao","pedido":{"intencao":"registrar_venda"}}""")]
    [InlineData("""{"tipo":"quitacao","pedido":{"intencao":"informar_pagamento","possuiAmbiguidade":true}}""")]
    public async Task OperacaoIncompativelNaoAbreFormulario(string json)
    {
        var r = await Interpretar(json);
        Assert.Equal("esclarecer", r.Tipo);
        Assert.Null(r.Pedido);
    }

    [Fact]
    public async Task PerguntaNaoViraOperacaoMesmoComPedidoInterno()
    {
        var r = await Interpretar("""
            {"tipo":"conversa","resposta":"Veja Contas a receber.","pedido":{"intencao":"informar_pagamento"}}
            """);
        Assert.Equal("conversa", r.Tipo);
        Assert.Null(r.Pedido);
    }
}
