
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace SimonAguas.API.Servicos.Assistente;

public sealed class ServicoGemini : IServicoInteligenciaArtificial
{
    private readonly HttpClient _httpClient;
    private readonly ConfiguracaoGemini _configuracao;
    private readonly ControladorConsumoGemini _consumo;

    public ServicoGemini(
        HttpClient httpClient,
        IOptions<ConfiguracaoGemini> configuracao,
        ControladorConsumoGemini consumo)
    {
        _httpClient = httpClient;
        _configuracao = configuracao.Value;
        _consumo = consumo;
    }

    public async Task<string> GerarRespostaAsync(
        string instrucao,
        string mensagem,
        CancellationToken cancellationToken = default,
        bool retornarJson = false)
    {
        if (string.IsNullOrWhiteSpace(_configuracao.ApiKey))
        {
            throw new InvalidOperationException(
                "A chave do Gemini não foi configurada.");
        }

        if (string.IsNullOrWhiteSpace(_configuracao.Modelo))
        {
            throw new InvalidOperationException(
                "O modelo do Gemini não foi configurado.");
        }

        if (string.IsNullOrWhiteSpace(mensagem))
        {
            throw new ArgumentException(
                "A mensagem não pode estar vazia.");
        }

        if (_configuracao.MaximoTentativas <= 0 ||
            _configuracao.IntervaloInicialMilissegundos <= 0 ||
            _configuracao.IntervaloMaximoMilissegundos <
                _configuracao.IntervaloInicialMilissegundos ||
            _configuracao.TempoLimiteSegundos <= 0)
        {
            throw new InvalidOperationException(
                "As configurações de resiliência são inválidas.");
        }

        var corpo = new
        {
            system_instruction = new
            {
                parts = new[]
                {
                    new { text = instrucao }
                }
            },

            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new[]
                    {
                        new { text = mensagem }
                    }
                }
            },

            generationConfig = new
            {
                temperature = 0.2,

                maxOutputTokens =
                    _configuracao.MaximoTokensSaida,

                responseMimeType = retornarJson
                    ? "application/json"
                    : "text/plain"
            }
        };

        var modelo = Uri.EscapeDataString(
            _configuracao.Modelo);

        using var prazo = CancellationTokenSource
            .CreateLinkedTokenSource(cancellationToken);

        prazo.CancelAfter(
            TimeSpan.FromSeconds(
                _configuracao.TempoLimiteSegundos));

        var token = prazo.Token;

        try
        {
            for (int tentativa = 1;
                 tentativa <= _configuracao.MaximoTentativas;
                 tentativa++)
            {
                token.ThrowIfCancellationRequested();

                TimeSpan intervalo = CalcularIntervalo(tentativa);

                try
                {
                    using var permissao =
                        await _consumo.AdquirirPermissaoAsync(token);

                    using var requisicao = new HttpRequestMessage(
                        HttpMethod.Post,
                        $"v1beta/models/{modelo}:generateContent");

                    requisicao.Headers.Add(
                        "x-goog-api-key",
                        _configuracao.ApiKey);

                    requisicao.Content = JsonContent.Create(corpo);

                    using var resposta = await _httpClient.SendAsync(
                        requisicao,
                        token);

                    if (resposta.IsSuccessStatusCode)
                    {
                        return await ExtrairRespostaAsync(
                            resposta,
                            token);
                    }

                    if (!ErroTemporario(resposta.StatusCode) ||
                        tentativa == _configuracao.MaximoTentativas)
                    {
                        throw CriarExcecao(resposta.StatusCode);
                    }

                    var retryAfter = resposta.Headers.RetryAfter;

                    if (retryAfter is not null)
                    {
                        var esperaServidor = retryAfter.Delta;

                        if (esperaServidor is null &&
                            retryAfter.Date is not null)
                        {
                            esperaServidor =
                                retryAfter.Date.Value -
                                DateTimeOffset.UtcNow;
                        }

                        if (esperaServidor is not null &&
                            esperaServidor.Value > intervalo)
                        {
                            intervalo = esperaServidor.Value;
                        }
                    }

                    if (intervalo > TimeSpan.FromMilliseconds(
                        _configuracao.IntervaloMaximoMilissegundos))
                    {
                        throw CriarExcecao(resposta.StatusCode);
                    }
                }
                catch (HttpRequestException ex)
                    when (ex.StatusCode is null &&
                          tentativa < _configuracao.MaximoTentativas &&
                          !token.IsCancellationRequested)
                {
                    // Falha temporária de comunicação.
                    // Uma nova tentativa será realizada.
                }

                await Task.Delay(intervalo, token);
            }

            throw new InvalidOperationException(
                "Não foi possível obter uma resposta do Gemini.");
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested &&
                  prazo.IsCancellationRequested)
        {
            throw new TimeoutException(
                "O Assistente Simon demorou demais para responder. " +
                "Tente novamente em alguns instantes.");
        }
    }

    private TimeSpan CalcularIntervalo(int tentativa)
    {
        var intervalo =
            _configuracao.IntervaloInicialMilissegundos *
            Math.Pow(2, tentativa - 1);

        intervalo = Math.Min(
            intervalo,
            _configuracao.IntervaloMaximoMilissegundos);

        return TimeSpan.FromMilliseconds(intervalo);
    }

    private static bool ErroTemporario(HttpStatusCode status)
    {
        return status is
            HttpStatusCode.RequestTimeout or
            HttpStatusCode.TooManyRequests or
            HttpStatusCode.InternalServerError or
            HttpStatusCode.BadGateway or
            HttpStatusCode.ServiceUnavailable or
            HttpStatusCode.GatewayTimeout;
    }

    private static HttpRequestException CriarExcecao(
        HttpStatusCode status)
    {
        var mensagem = status switch
        {
            HttpStatusCode.BadRequest =>
                "A solicitação enviada ao Gemini é inválida.",

            HttpStatusCode.Unauthorized =>
                "A autenticação do Gemini falhou.",

            HttpStatusCode.Forbidden =>
                "O acesso ao Gemini não foi autorizado.",

            HttpStatusCode.NotFound =>
                "O modelo do Gemini não foi encontrado.",

            HttpStatusCode.TooManyRequests =>
                "O limite de requisições do Gemini foi atingido.",

            HttpStatusCode.ServiceUnavailable =>
                "O Gemini está temporariamente indisponível.",

            _ =>
                $"Falha na comunicação com o Gemini. " +
                $"Código HTTP: {(int)status}."
        };

        return new HttpRequestException(
            mensagem,
            null,
            status);
    }

    private static async Task<string> ExtrairRespostaAsync(
        HttpResponseMessage resposta,
        CancellationToken cancellationToken)
    {
        await using var fluxo =
            await resposta.Content.ReadAsStreamAsync(
                cancellationToken);

        using var documento = await JsonDocument.ParseAsync(
            fluxo,
            cancellationToken: cancellationToken);

        var raiz = documento.RootElement;

        if (!raiz.TryGetProperty("candidates", out var candidatos) ||
            candidatos.ValueKind != JsonValueKind.Array ||
            candidatos.GetArrayLength() == 0)
        {
            throw new InvalidOperationException(
                "O Gemini não retornou uma resposta válida.");
        }

        var candidato = candidatos[0];

        if (!candidato.TryGetProperty("content", out var conteudo) ||
            !conteudo.TryGetProperty("parts", out var partes) ||
            partes.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException(
                "A resposta do Gemini não contém conteúdo.");
        }

        var textos = new List<string>();

        foreach (var parte in partes.EnumerateArray())
        {
            if (parte.TryGetProperty("thought", out var pensamento) &&
                pensamento.ValueKind == JsonValueKind.True)
            {
                continue;
            }

            if (parte.TryGetProperty("text", out var texto) &&
                texto.ValueKind == JsonValueKind.String)
            {
                var valor = texto.GetString();

                if (!string.IsNullOrWhiteSpace(valor))
                {
                    textos.Add(valor);
                }
            }
        }

        var resultado = string.Concat(textos).Trim();

        if (string.IsNullOrWhiteSpace(resultado))
        {
            throw new InvalidOperationException(
                "O Gemini retornou uma resposta vazia.");
        }

        return resultado;
    }
}
