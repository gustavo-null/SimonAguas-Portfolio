using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class LimpezaRodapeWhatsAppAssistenteTestes
{
    private static string Limpar(string texto) =>
        new LimpezaTextoOcrAssistente().Limpar(texto);

    // Amostra sintética baseada nos fragmentos visíveis no print de teste.
    private const string OcrComFigurinha = """
        Boa tarde, gostaria de 12 galão de água para
        entregar aqui em Aguaí na minhaloja ,..6
        e: O
        15:26
        6 Mensagem O (9) Q
        < 6) IO
        """;

    [Fact]
    public void RemoveRodapeEFragmentosDeFigurinhaSemAlterarPedido()
    {
        Assert.Equal(
            "Boa tarde, gostaria de 12 galão de água para\nentregar aqui em Aguaí na minha loja",
            Limpar(OcrComFigurinha));
    }

    [Fact]
    public void TextoLimpoPermitePrepararPedidoMantendoReferenciaLocal()
    {
        var protecao = new ProtecaoDadosAssistente().Proteger(Limpar(OcrComFigurinha));
        var previa = new PreparacaoComercialOcrAssistente().Preparar(protecao);

        Assert.Equal(12, previa.Quantidade);
        Assert.Equal("água", previa.Produto);
        Assert.Equal("entrega", previa.Recebimento);
        Assert.Equal("Aguaí na minha loja", previa.EnderecoLocal);
        Assert.Null(previa.TipoVenda);
        Assert.Null(previa.FormaPagamento);
        Assert.DoesNotContain("Aguaí", previa.MensagemComercial);
    }

    [Theory]
    [InlineData("Quero 2 Demoágua\n15:26\n6 Mensagem O (9) Q\n< O /\\", "Quero 2 Demoágua")]
    [InlineData("fico devendo 00:43 4\n(P Mensagem O (9) O\n< 6) IO", "fico devendo")]
    [InlineData("Quero 2 Demoágua\n12\n15:26\n6 Mensagem O (9) Q", "Quero 2 Demoágua\n12")]
    [InlineData("Entrega às 15:26\n6 Mensagem O (9) Q", "Entrega às 15:26")]
    [InlineData("Quero 12 garrafões\n15:26", "Quero 12 garrafões\n15:26")]
    [InlineData("Entregar aqui em Aguaí na minhaloja ,..6", "Entregar aqui em Aguaí na minhaloja ,..6")]
    [InlineData("Entregar aqui em Aguaí na minha loja, 6\n15:26\n6 Mensagem O (9) Q", "Entregar aqui em Aguaí na minha loja, 6")]
    [InlineData("Entregar aqui em Aguaí na minha loja ,..6\n15:26\n6 Mensagem O (9) Q", "Entregar aqui em Aguaí na minha loja ,..6")]
    [InlineData("Quero 2 Demoágua\ne: O\nMensagem", "Quero 2 Demoágua\ne: O")]
    [InlineData("a mensagem do cliente\nQuero 2 Demoágua", "a mensagem do cliente\nQuero 2 Demoágua")]
    [InlineData("Quero 2 Demoágua\n6 Mensagem O (9) Q\nVou pagar amanhã", "Quero 2 Demoágua\n6 Mensagem O (9) Q\nVou pagar amanhã")]
    public void RemoveSomenteRuidoContextual(string original, string esperado)
    {
        Assert.Equal(esperado, Limpar(original));
    }
}
