using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using SimonAguas.API.Controllers;
using SimonAguas.API.Servicos.Assistente;
using SkiaSharp;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class AssistenteImagensHttpTestes
{
    private const string Texto = """
        Hoje
        Manda duas Demoágua
        É só a troca da água
        Entrega na Rua das Flores, 85
        Amanhã eu pago no Pix
        """;

    private sealed class Ambiente : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "SimonAguas.API";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class ExtracaoFalsa : IExtracaoOcrAssistente
    {
        private int _chamadas;
        public int Chamadas => _chamadas;
        public Func<Stream, CancellationToken, Task<ResultadoOcrAssistente>>? Acao { get; init; }

        public async Task<ResultadoOcrAssistente> ExtrairAsync(Stream origem, CancellationToken token)
        {
            Interlocked.Increment(ref _chamadas);
            if (Acao is not null)
                return await Acao(origem, token);

            // Utiliza a validação real, simula apenas o texto produzido pelo Tesseract.
            var imagem = await new ValidadorImagemAssistente().ValidarAsync(origem, token);
            return new ResultadoOcrAssistente(Texto, imagem);
        }
    }

    [Fact]
    public async Task ExtraiImagemRealELimpaProtegeTextoSemAutorizarIa()
    {
        var extracao = new ExtracaoFalsa();
        var c = Criar(extracao, CriarPng(), "application/octet-stream");
        var ok = Assert.IsType<OkObjectResult>(await c.Extrair(default));
        var json = JsonSerializer.SerializeToElement(ok.Value);

        Assert.Contains("Hoje", json.GetProperty("textoOriginal").GetString()!);
        Assert.DoesNotContain("Hoje", json.GetProperty("textoLimpo").GetString()!);
        Assert.Contains("Rua das Flores, 85", json.GetProperty("textoLimpo").GetString()!);
        Assert.DoesNotContain("Rua das Flores", json.GetProperty("textoProtegido").GetString()!);
        Assert.Contains("[ENDERECO_01]", json.GetProperty("textoProtegido").GetString()!);
        Assert.Equal("ENDERECO", json.GetProperty("dadosIdentificados")[0].GetProperty("tipo").GetString());
        Assert.False(json.GetProperty("envioAutorizado").GetBoolean());
        Assert.True(json.GetProperty("requerRevisao").GetBoolean());
        Assert.Equal(0, json.GetProperty("requisicoesGemini").GetInt32());
        Assert.Equal("image/png", json.GetProperty("imagem").GetProperty("formato").GetString());
        Assert.Equal(40, json.GetProperty("imagem").GetProperty("largura").GetInt32());
        Assert.Equal(48, json.GetProperty("imagem").GetProperty("altura").GetInt32());
        Assert.False(json.GetProperty("imagem").TryGetProperty("sha256", out _));
        Assert.Equal(1, extracao.Chamadas);
    }

    [Fact]
    public async Task FormatoRealNaoDependeDoMimeDeclarado()
    {
        var extracao = new ExtracaoFalsa();
        var c = Criar(extracao, CriarPng(), "image/jpeg");
        var ok = Assert.IsType<OkObjectResult>(await c.Extrair(default));
        var json = JsonSerializer.SerializeToElement(ok.Value);
        Assert.Equal("image/png", json.GetProperty("imagem").GetProperty("formato").GetString());
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("multipart/form-data")]
    [InlineData("image/gif")]
    [InlineData(null)]
    public async Task TipoNaoPermitidoNaoAcionaOcr(string? tipo)
    {
        var extracao = new ExtracaoFalsa();
        var c = Criar(extracao, CriarPng(), tipo);
        Assert.Equal(415, Assert.IsType<ObjectResult>(await c.Extrair(default)).StatusCode);
        Assert.Equal(0, extracao.Chamadas);
    }

    [Fact]
    public async Task CorpoVazioNaoAcionaOcr()
    {
        var extracao = new ExtracaoFalsa();
        var c = Criar(extracao, [], "image/png");
        Assert.IsType<BadRequestObjectResult>(await c.Extrair(default));
        Assert.Equal(0, extracao.Chamadas);
    }

    [Fact]
    public async Task ContentLengthExcessivoNaoAcionaOcr()
    {
        var extracao = new ExtracaoFalsa();
        var c = Criar(extracao, [1], "image/png");
        c.Request.ContentLength = ValidadorImagemAssistente.MaximoBytes + 1;
        Assert.Equal(413, Assert.IsType<ObjectResult>(await c.Extrair(default)).StatusCode);
        Assert.Equal(0, extracao.Chamadas);
    }

    [Fact]
    public async Task ConteudoInvalidoRejeitadoPelaValidacaoReal()
    {
        var extracao = new ExtracaoFalsa();
        var c = Criar(extracao, new byte[20], "image/png");
        Assert.IsType<UnprocessableEntityObjectResult>(await c.Extrair(default));
        Assert.Equal(1, extracao.Chamadas);
    }

    [Fact]
    public async Task SemContentLengthAindaValidaLimiteReal()
    {
        var extracao = new ExtracaoFalsa();
        var c = Criar(extracao, new byte[ValidadorImagemAssistente.MaximoBytes + 1], "application/octet-stream");
        c.Request.ContentLength = null;
        Assert.IsType<UnprocessableEntityObjectResult>(await c.Extrair(default));
        Assert.Equal(1, extracao.Chamadas);
    }

    [Fact]
    public async Task TextoSemConteudoUtilNaoRetornaSucesso()
    {
        var extracao = new ExtracaoFalsa
        {
            Acao = (_, _) => Task.FromResult(new ResultadoOcrAssistente("Hoje\nOntem",
                new ImagemValidadaAssistente("image/png", 40, 48, "hash")))
        };
        var c = Criar(extracao, CriarPng(), "image/png");
        Assert.IsType<UnprocessableEntityObjectResult>(await c.Extrair(default));
    }

    [Fact]
    public async Task PrazoExcedidoRetorna504ELiberaControle()
    {
        var extracao = new ExtracaoFalsa { Acao = (_, _) => throw new TimeoutException("Interno") };
        var c = Criar(extracao, CriarPng(), "image/png");
        Assert.Equal(504, Assert.IsType<ObjectResult>(await c.Extrair(default)).StatusCode);

        var seguinte = Criar(new ExtracaoFalsa(), CriarPng(), "image/png");
        Assert.IsType<OkObjectResult>(await seguinte.Extrair(default));
    }

    [Fact]
    public async Task FalhaInternaRetorna503SemExporDetalhes()
    {
        var extracao = new ExtracaoFalsa { Acao = (_, _) => throw new InvalidOperationException("Caminho privado") };
        var c = Criar(extracao, CriarPng(), "image/png");
        var erro = Assert.IsType<ObjectResult>(await c.Extrair(default));
        Assert.Equal(503, erro.StatusCode);
        Assert.DoesNotContain("Caminho privado", JsonSerializer.Serialize(erro.Value));
    }

    [Fact]
    public async Task RequisicaoCanceladaNaoAcionaOcr()
    {
        var extracao = new ExtracaoFalsa();
        var c = Criar(extracao, CriarPng(), "image/png");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => c.Extrair(new CancellationToken(true)));
        Assert.Equal(0, extracao.Chamadas);
    }

    [Fact]
    public async Task CancelamentoDuranteOcrLiberaControle()
    {
        using var cancelamento = new CancellationTokenSource();
        var extracao = new ExtracaoFalsa
        {
            Acao = (_, token) =>
            {
                cancelamento.Cancel();
                token.ThrowIfCancellationRequested();
                throw new InvalidOperationException();
            }
        };
        var c = Criar(extracao, CriarPng(), "image/png");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => c.Extrair(cancelamento.Token));
        var seguinte = Criar(new ExtracaoFalsa(), CriarPng(), "image/png");
        Assert.IsType<OkObjectResult>(await seguinte.Extrair(default));
    }

    [Fact]
    public async Task UploadSimultaneoNaoEntraEmFila()
    {
        var iniciou = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var liberar = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var extracao = new ExtracaoFalsa
        {
            Acao = async (fluxo, token) =>
            {
                iniciou.TrySetResult(true);
                await liberar.Task.WaitAsync(token);
                var imagem = await new ValidadorImagemAssistente().ValidarAsync(fluxo, token);
                return new ResultadoOcrAssistente(Texto, imagem);
            }
        };
        var primeiro = Criar(extracao, CriarPng(), "image/png").Extrair(default);
        try
        {
            await iniciou.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var segundo = Criar(extracao, CriarPng(), "image/png");
            Assert.Equal(429, Assert.IsType<ObjectResult>(await segundo.Extrair(default)).StatusCode);
            Assert.Equal(1, extracao.Chamadas);
        }
        finally
        {
            liberar.TrySetResult(true);
            await primeiro;
        }
        Assert.IsType<OkObjectResult>(await primeiro);
    }

    [Fact]
    public async Task ProducaoPermaneceBloqueada()
    {
        var extracao = new ExtracaoFalsa();
        var c = Criar(extracao, CriarPng(), "image/png", ambiente: "Production");
        Assert.IsType<NotFoundResult>(await c.Extrair(default));
        Assert.Equal(0, extracao.Chamadas);
    }

    [Fact]
    public async Task SemUsuarioNaoAcionaOcr()
    {
        var extracao = new ExtracaoFalsa();
        var c = Criar(extracao, CriarPng(), "image/png", usuario: null);
        Assert.IsType<UnauthorizedResult>(await c.Extrair(default));
        Assert.Equal(0, extracao.Chamadas);
    }

    [Fact]
    public async Task IdentidadeNaoAutenticadaComClaimNaoAcionaOcr()
    {
        var extracao = new ExtracaoFalsa();
        var c = Criar(extracao, CriarPng(), "image/png");
        c.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, "lucas-id") }));

        Assert.IsType<UnauthorizedResult>(await c.Extrair(default));
        Assert.Equal(0, extracao.Chamadas);
    }

    private static AssistenteImagensController Criar(ExtracaoFalsa extracao, byte[] dados,
        string? tipo, string? usuario = "lucas-id", string ambiente = "Development")
    {
        var contexto = new DefaultHttpContext();
        contexto.User = usuario is null ? new ClaimsPrincipal(new ClaimsIdentity()) :
            new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, usuario) }, "Teste"));
        contexto.Request.Body = new MemoryStream(dados, writable: false);
        contexto.Request.ContentLength = dados.Length;
        contexto.Request.ContentType = tipo;
        return new AssistenteImagensController(new Ambiente { EnvironmentName = ambiente }, extracao)
        { ControllerContext = new ControllerContext { HttpContext = contexto } };
    }

    private static byte[] CriarPng()
    {
        using var bitmap = new SKBitmap(40, 48);
        bitmap.Erase(SKColors.White);
        using var imagem = SKImage.FromBitmap(bitmap);
        using var dados = imagem.Encode(SKEncodedImageFormat.Png, 90);
        return dados.ToArray();
    }
}
