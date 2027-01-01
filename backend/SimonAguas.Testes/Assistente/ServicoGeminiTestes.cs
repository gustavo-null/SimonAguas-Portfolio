
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Diagnostics;
using Microsoft.Extensions.Options;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class ServicoGeminiTestes
{
    private const string RespostaValida = """
        {
            "candidates": [
                {
                    "content": {
                        "parts": [
                            {
                                "text": "Resposta de teste"
                            }
                        ]
                    }
                }
            ]
        }
        """;

    private static ConfiguracaoGemini CriarConfiguracao()
    {
        return new ConfiguracaoGemini
        {
            ApiKey = "chave-ficticia-de-teste",
            Modelo = "modelo-ficticio",
            MaximoTentativas = 3,
            IntervaloInicialMilissegundos = 1,
            IntervaloMaximoMilissegundos = 10,
            TempoLimiteSegundos = 5,
            LimiteRequisicoesPorMinuto = 12,
            LimiteRequisicoesPorDia = 450,
            MaximoRequisicoesSimultaneas = 2
        };
    }

    private static HttpResponseMessage CriarResposta(
        HttpStatusCode status)
    {
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(
                status == HttpStatusCode.OK
                    ? RespostaValida
                    : "{}",
                Encoding.UTF8,
                "application/json")
        };
    }

    // ==========================================
    // RESPOSTAS BEM-SUCEDIDAS
    // ==========================================

    [Fact]
    public async Task RespostaValida_DeveRetornarTexto()
    {
        using var ambiente = new AmbienteTeste(
            HttpStatusCode.OK);

        var resultado = await ambiente.Servico
            .GerarRespostaAsync("Instrução", "Mensagem");

        Assert.Equal("Resposta de teste", resultado);
        Assert.Equal(1, ambiente.Handler.Tentativas);

        Assert.Equal(
            1,
            ambiente.Consumo.ConsultarConsumo().RequisicoesHoje);
    }

    // ==========================================
    // ERROS TEMPORÁRIOS
    // ==========================================

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    public async Task ErroTemporario_DeveTentarNovamente(
        HttpStatusCode status)
    {
        using var ambiente = new AmbienteTeste(
            status,
            HttpStatusCode.OK);

        var resultado = await ambiente.Servico
            .GerarRespostaAsync("Instrução", "Mensagem");

        Assert.Equal("Resposta de teste", resultado);
        Assert.Equal(2, ambiente.Handler.Tentativas);

        Assert.Equal(
            2,
            ambiente.Consumo.ConsultarConsumo().RequisicoesHoje);
    }

    // ==========================================
    // ERROS PERMANENTES
    // ==========================================

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task ErroPermanente_NaoDeveRepetir(
        HttpStatusCode status)
    {
        using var ambiente = new AmbienteTeste(status);

        var erro = await Assert.ThrowsAsync<HttpRequestException>(
            () => ambiente.Servico.GerarRespostaAsync(
                "Instrução",
                "Mensagem"));

        Assert.Equal(status, erro.StatusCode);
        Assert.Equal(1, ambiente.Handler.Tentativas);
    }

    // ==========================================
    // CONTROLE DE TENTATIVAS
    // ==========================================

    [Fact]
    public async Task FalhasSucessivas_DevemRespeitarMaximoTentativas()
    {
        using var ambiente = new AmbienteTeste(
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.ServiceUnavailable);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => ambiente.Servico.GerarRespostaAsync(
                "Instrução",
                "Mensagem"));

        Assert.Equal(3, ambiente.Handler.Tentativas);

        Assert.Equal(
            3,
            ambiente.Consumo.ConsultarConsumo().RequisicoesHoje);
    }

    [Fact]
    public async Task TerceiraTentativa_DevePoderRecuperarFalha()
    {
        using var ambiente = new AmbienteTeste(
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.OK);

        var resultado = await ambiente.Servico
            .GerarRespostaAsync("Instrução", "Mensagem");

        Assert.Equal("Resposta de teste", resultado);
        Assert.Equal(3, ambiente.Handler.Tentativas);
    }

    // ==========================================
    // CONTROLE DE CONSUMO
    // ==========================================

    [Fact]
    public async Task LimiteDeConsumo_DeveImpedirNovaTentativa()
    {
        var configuracao = CriarConfiguracao();

        configuracao.LimiteRequisicoesPorDia = 1;

        using var ambiente = new AmbienteTeste(
            configuracao,
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.OK);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ambiente.Servico.GerarRespostaAsync(
                "Instrução",
                "Mensagem"));

        Assert.Equal(1, ambiente.Handler.Tentativas);
    }

    // ==========================================
    // CANCELAMENTO
    // ==========================================

    [Fact]
    public async Task Cancelamento_NaoDeveEnviarRequisicao()
    {
        using var ambiente = new AmbienteTeste(
            HttpStatusCode.OK);

        using var cancelamento =
            new CancellationTokenSource();

        cancelamento.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ambiente.Servico.GerarRespostaAsync(
                "Instrução",
                "Mensagem",
                cancelamento.Token));

        Assert.Equal(0, ambiente.Handler.Tentativas);

        Assert.Equal(
            0,
            ambiente.Consumo.ConsultarConsumo().RequisicoesHoje);
    }

    // ==========================================
    // CONFIGURAÇÕES AUSENTES
    // ==========================================

    [Fact]
    public async Task ChaveAusente_NaoDeveEnviarRequisicao()
    {
        var configuracao = CriarConfiguracao();

        configuracao.ApiKey = string.Empty;

        using var ambiente = new AmbienteTeste(
            configuracao,
            HttpStatusCode.OK);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ambiente.Servico.GerarRespostaAsync(
                "Instrução",
                "Mensagem"));

        Assert.Equal(0, ambiente.Handler.Tentativas);
    }

    [Fact]
    public async Task ModeloAusente_NaoDeveEnviarRequisicao()
    {
        var configuracao = CriarConfiguracao();

        configuracao.Modelo = string.Empty;

        using var ambiente = new AmbienteTeste(
            configuracao,
            HttpStatusCode.OK);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ambiente.Servico.GerarRespostaAsync(
                "Instrução",
                "Mensagem"));

        Assert.Equal(0, ambiente.Handler.Tentativas);
    }

    // ==========================================
    // RETRY-AFTER
    // ==========================================

    [Fact]
    public async Task RetryAfterLongo_NaoDeveRepetirImediatamente()
    {
        var configuracao = CriarConfiguracao();

        var opcoes = Options.Create(configuracao);

        int tentativas = 0;

        using var handler = new HandlerPersonalizado(
            (requisicao, token) =>
            {
                tentativas++;

                var resposta = CriarResposta(
                    HttpStatusCode.TooManyRequests);

                resposta.Headers.RetryAfter =
                    new RetryConditionHeaderValue(
                        TimeSpan.FromSeconds(60));

                return Task.FromResult(resposta);
            });

        using var cliente = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://teste.invalid/")
        };

        using var consumo = new ControladorConsumoGemini(opcoes);

        var servico = new ServicoGemini(
            cliente,
            opcoes,
            consumo);

        var erro = await Assert.ThrowsAsync<HttpRequestException>(
            () => servico.GerarRespostaAsync(
                "Instrução",
                "Mensagem"));

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            erro.StatusCode);

        Assert.Equal(1, tentativas);
    }

    [Fact]
    public async Task RetryAfterCurto_DevePermitirNovaTentativa()
    {
        var configuracao = CriarConfiguracao();

        configuracao.IntervaloMaximoMilissegundos = 2000;

        var opcoes = Options.Create(configuracao);

        int tentativas = 0;

        using var handler = new HandlerPersonalizado(
            (requisicao, token) =>
            {
                tentativas++;

                if (tentativas == 1)
                {
                    var resposta = CriarResposta(
                        HttpStatusCode.TooManyRequests);

                    resposta.Headers.RetryAfter =
                        new RetryConditionHeaderValue(
                            TimeSpan.FromSeconds(1));

                    return Task.FromResult(resposta);
                }

                return Task.FromResult(
                    CriarResposta(HttpStatusCode.OK));
            });

        using var cliente = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://teste.invalid/")
        };

        using var consumo = new ControladorConsumoGemini(opcoes);

        var servico = new ServicoGemini(
            cliente,
            opcoes,
            consumo);

        var cronometro = Stopwatch.StartNew();

        var resultado = await servico.GerarRespostaAsync(
            "Instrução",
            "Mensagem");

        cronometro.Stop();

        Assert.Equal("Resposta de teste", resultado);
        Assert.Equal(2, tentativas);

        Assert.True(
            cronometro.Elapsed >=
                TimeSpan.FromMilliseconds(900));
    }

    // ==========================================
    // FALHAS DE CONEXÃO
    // ==========================================

    [Fact]
    public async Task FalhaDeConexao_DevePermitirRecuperacao()
    {
        var opcoes = Options.Create(CriarConfiguracao());

        int tentativas = 0;

        using var handler = new HandlerPersonalizado(
            (requisicao, token) =>
            {
                tentativas++;

                if (tentativas == 1)
                {
                    throw new HttpRequestException(
                        "Falha de conexão simulada.");
                }

                return Task.FromResult(
                    CriarResposta(HttpStatusCode.OK));
            });

        using var cliente = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://teste.invalid/")
        };

        using var consumo = new ControladorConsumoGemini(opcoes);

        var servico = new ServicoGemini(
            cliente,
            opcoes,
            consumo);

        var resultado = await servico.GerarRespostaAsync(
            "Instrução",
            "Mensagem");

        Assert.Equal("Resposta de teste", resultado);
        Assert.Equal(2, tentativas);

        Assert.Equal(
            2,
            consumo.ConsultarConsumo().RequisicoesHoje);
    }

    // ==========================================
    // TEMPO LIMITE
    // ==========================================

    [Fact]
    public async Task TempoLimite_DeveEncerrarOperacao()
    {
        var configuracao = CriarConfiguracao();

        configuracao.TempoLimiteSegundos = 1;

        var opcoes = Options.Create(configuracao);

        int tentativas = 0;

        using var handler = new HandlerPersonalizado(
            async (requisicao, token) =>
            {
                tentativas++;

                await Task.Delay(
                    TimeSpan.FromSeconds(30),
                    token);

                return CriarResposta(HttpStatusCode.OK);
            });

        using var cliente = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://teste.invalid/")
        };

        using var consumo = new ControladorConsumoGemini(opcoes);

        var servico = new ServicoGemini(
            cliente,
            opcoes,
            consumo);

        await Assert.ThrowsAsync<TimeoutException>(
            () => servico.GerarRespostaAsync(
                "Instrução",
                "Mensagem"));

        Assert.Equal(1, tentativas);
    }

    // ==========================================
    // CANCELAMENTO DURANTE O ENVIO
    // ==========================================

    [Fact]
    public async Task CancelamentoDuranteEnvio_DeveInterromperOperacao()
    {
        var opcoes = Options.Create(CriarConfiguracao());

        using var cancelamento =
            new CancellationTokenSource();

        int tentativas = 0;

        using var handler = new HandlerPersonalizado(
            (requisicao, token) =>
            {
                tentativas++;

                cancelamento.Cancel();

                token.ThrowIfCancellationRequested();

                return Task.FromResult(
                    CriarResposta(HttpStatusCode.OK));
            });

        using var cliente = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://teste.invalid/")
        };

        using var consumo = new ControladorConsumoGemini(opcoes);

        var servico = new ServicoGemini(
            cliente,
            opcoes,
            consumo);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => servico.GerarRespostaAsync(
                "Instrução",
                "Mensagem",
                cancelamento.Token));

        Assert.Equal(1, tentativas);
    }

    // ==========================================
    // HANDLER FALSO
    // ==========================================

    private sealed class HandlerFalso : HttpMessageHandler
    {
        private readonly Queue<HttpStatusCode> _respostas;

        public int Tentativas { get; private set; }

        public HandlerFalso(
            params HttpStatusCode[] respostas)
        {
            _respostas = new Queue<HttpStatusCode>(respostas);
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Tentativas++;

            if (_respostas.Count == 0)
            {
                throw new InvalidOperationException(
                    "Foi realizada uma tentativa inesperada.");
            }

            return Task.FromResult(
                CriarResposta(_respostas.Dequeue()));
        }
    }

    // ==========================================
    // HANDLER PERSONALIZADO
    // ==========================================

    private sealed class HandlerPersonalizado : HttpMessageHandler
    {
        private readonly Func<
            HttpRequestMessage,
            CancellationToken,
            Task<HttpResponseMessage>> _acao;

        public HandlerPersonalizado(
            Func<
                HttpRequestMessage,
                CancellationToken,
                Task<HttpResponseMessage>> acao)
        {
            _acao = acao;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return _acao(request, cancellationToken);
        }
    }

    // ==========================================
    // AMBIENTE DE TESTES
    // ==========================================

    private sealed class AmbienteTeste : IDisposable
    {
        private readonly HttpClient _httpClient;

        public HandlerFalso Handler { get; }

        public ControladorConsumoGemini Consumo { get; }

        public ServicoGemini Servico { get; }

        public AmbienteTeste(
            params HttpStatusCode[] respostas)
            : this(CriarConfiguracao(), respostas)
        {
        }

        public AmbienteTeste(
            ConfiguracaoGemini configuracao,
            params HttpStatusCode[] respostas)
        {
            var opcoes = Options.Create(configuracao);

            Handler = new HandlerFalso(respostas);

            _httpClient = new HttpClient(Handler)
            {
                BaseAddress = new Uri("https://teste.invalid/")
            };

            Consumo = new ControladorConsumoGemini(opcoes);

            Servico = new ServicoGemini(
                _httpClient,
                opcoes,
                Consumo);
        }

        public void Dispose()
        {
            _httpClient.Dispose();
            Consumo.Dispose();
        }
    }
}
