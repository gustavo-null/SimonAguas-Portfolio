using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class ClientesInteligentesAssistenteTestes
{
    [Theory]
    [InlineData("João Teste pagou os 12 reais pelo Pix.", "João Teste")]
    [InlineData("joao teste devolveu um garrafão.", "joao teste")]
    [InlineData("Recebi o pix de JOÃO TESTE, 12 reais.", "JOÃO TESTE")]
    public void ProtegeCadastroMentionadoSemEnviarLista(string texto, string esperado)
    {
        var previa = ConversaContextualAssistenteServico.Preparar(texto, [], false,
            ["João Teste", "Maria Outra"]);
        var cliente = Assert.Single(previa.DadosLocais.Where(x => x.Tipo == "CLIENTE"));
        Assert.Equal(esperado, cliente.ValorOriginal);
        Assert.Contains(cliente.Identificador, previa.TextoParaEnviar);
        Assert.DoesNotContain(esperado, previa.TextoParaEnviar);
        Assert.DoesNotContain("Maria Outra", previa.TextoParaEnviar);
    }

    [Fact]
    public void ProtegeNomeNaturalNaoCadastrado()
    {
        var r = new ProtecaoDadosAssistente().Proteger("João Teste pagou os 12 reais pelo Pix.");
        Assert.Equal("João Teste", Assert.Single(r.DadosProtegidos).ValorOriginal);
        Assert.Contains("pagou os 12 reais pelo Pix", r.TextoProtegido);
    }

    private sealed class IaFalsa : IServicoInteligenciaArtificial
    {
        public Task<string> GerarRespostaAsync(string instrucao, string mensagem,
            CancellationToken cancellationToken = default, bool retornarJson = false)
            => Task.FromResult("""
                {"tipo":"quitacao","resposta":"Confira.","pedido":{"intencao":"informar_pagamento",
                "cliente":null,"telefone":null,"formaPagamento":"pix","valorPagamentoInformado":12,
                "itens":[],"alternativas":[]}}
                """);
    }

    [Theory]
    [InlineData("João Teste pagou 12 no Pix.", false, "João Teste")]
    [InlineData("João Teste pagou 12 no Pix.", true, null)]
    [InlineData("João Teste e Maria Outra pagaram no Pix.", false, null)]
    [InlineData("Pagou 12 no Pix.", false, null)]
    public async Task SugereSomenteNomeUnicoDaMensagemAtual(string texto, bool imagem, string? esperado)
    {
        var previa = ConversaContextualAssistenteServico.Preparar(texto,
            imagem ? [] : ["Maria Outra comprou água."], imagem, ["João Teste", "Maria Outra"]);
        var r = await new ConversaContextualAssistenteServico(new IaFalsa()).InterpretarAsync(previa);
        Assert.Equal("quitacao", r.Tipo);
        Assert.Equal(esperado, r.Pedido!.Cliente);
    }
}
