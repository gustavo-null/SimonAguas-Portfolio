using System.Text.Json;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class ConsultasReaisAssistenteTestes
{
    private sealed class IaFalsa(string resposta) : IServicoInteligenciaArtificial
    {
        public int Chamadas { get; private set; }
        public string? Mensagem { get; private set; }
        public Task<string> GerarRespostaAsync(string instrucao, string mensagem,
            CancellationToken cancellationToken = default, bool retornarJson = false)
        {
            Assert.True(retornarJson);
            Assert.Contains("CONSULTAS REAIS", instrucao);
            Mensagem = mensagem;
            Chamadas++;
            return Task.FromResult(resposta);
        }
    }

    private static Task<ResultadoContextualAssistente> Interpretar(string json, bool imagem = false) =>
        new ConversaContextualAssistenteServico(new IaFalsa(json)).InterpretarAsync(
            ConversaContextualAssistenteServico.Preparar("Quanto João Teste deve?", [], imagem, ["João Teste"]));

    [Fact]
    public async Task ConsultaFinanceiraClassificaSemInventarValor()
    {
        var r = await Interpretar("""
            {"tipo":"consulta","resposta":"Saldo R$ 999999","pedido":null,"vaziosDeclarados":null,
             "consulta":{"assunto":"financeiro","periodo":"mensal"}}
            """);
        Assert.Equal("consulta", r.Tipo);
        Assert.NotNull(r.Consulta);
        Assert.Equal("financeiro", r.Consulta!.Assunto);
        Assert.Equal("mensal", r.Consulta.Periodo);
        Assert.DoesNotContain("999999", r.Resposta);
        Assert.Null(r.Pedido);
    }

    [Theory]
    [InlineData("[CLIENTE_01]", "João Teste")]
    [InlineData("[CLIENTE_99]", null)]
    [InlineData("Nome inventado", null)]
    public async Task ClienteSoPodeVirDeMarcadorProtegido(string identificador, string? esperado)
    {
        var ia = new IaFalsa(JsonSerializer.Serialize(new
        {
            tipo = "consulta",
            consulta = new { assunto = "cliente", cliente = identificador },
            pedido = (object?)null,
            vaziosDeclarados = (int?)null
        }));
        var previa = ConversaContextualAssistenteServico.Preparar(
            "Quanto João Teste deve?", [], false, ["João Teste", "Maria Outra"]);
        var r = await new ConversaContextualAssistenteServico(ia).InterpretarAsync(previa);
        Assert.Equal("consulta", r.Tipo);
        Assert.Equal(esperado, r.Consulta!.Cliente);
        Assert.Equal(1, ia.Chamadas);
        Assert.DoesNotContain("João Teste", ia.Mensagem!);
        Assert.DoesNotContain("Maria Outra", ia.Mensagem!);
    }

    [Theory]
    [InlineData("{\"assunto\":\"excluir_cliente\"}")]
    [InlineData("{\"assunto\":\"financeiro\",\"periodo\":\"ano\"}")]
    [InlineData("{\"assunto\":\"estoque\",\"periodo\":\"mensal\"}")]
    [InlineData("{\"assunto\":\"receber\",\"filtro\":\"pagar\"}")]
    [InlineData("{\"assunto\":\"estoque\",\"cliente\":\"[CLIENTE_01]\"}")]
    public async Task RejeitaConsultasForaDaListaPermitida(string consulta)
    {
        var json = "{\"tipo\":\"consulta\",\"consulta\":" + consulta + "}";
        var r = await Interpretar(json);
        Assert.Equal("esclarecer", r.Tipo);
        Assert.Null(r.Consulta);
        Assert.Null(r.Pedido);
    }

    [Fact]
    public async Task OcrNaoDisparaConsultaReal()
    {
        var r = await Interpretar("""
            {"tipo":"consulta","consulta":{"assunto":"estoque"}}
            """, imagem: true);
        Assert.Equal("esclarecer", r.Tipo);
        Assert.Null(r.Consulta);
    }

    [Fact]
    public async Task ConsultaMisturadaComPedidoNaoExecutaOperacao()
    {
        var r = await Interpretar("""
            {"tipo":"pedido","consulta":{"assunto":"estoque"},"pedido":{"intencao":"registrar_venda","itens":[{"produto":"Demoágua","quantidade":2}]}}
            """);
        Assert.Equal("esclarecer", r.Tipo);
        Assert.Null(r.Pedido);
        Assert.Null(r.Consulta);
    }

    [Fact]
    public async Task RejeitaUrlDoModelo()
    {
        await Assert.ThrowsAsync<JsonException>(() => Interpretar("""
            {"tipo":"consulta","consulta":{"assunto":"cliente","url":"https://exemplo.test"}}
            """));
    }

    [Fact]
    public async Task RejeitaAssuntosDuplicados()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => Interpretar("""
            {"tipo":"consulta","consulta":{"assunto":"cliente","Assunto":"estoque"}}
            """));
    }
}
