using SimonAguas.API.Servicos.Assistente;
using SkiaSharp;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public class ValidadorImagemAssistenteTestes
{
    private static byte[] Criar(SKEncodedImageFormat formato, int largura = 32, int altura = 48)
    {
        using var bitmap = new SKBitmap(largura, altura);
        bitmap.Erase(SKColors.White);
        using var imagem = SKImage.FromBitmap(bitmap);
        using var dados = imagem.Encode(formato, 90);
        return dados.ToArray();
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png, "image/png")]
    [InlineData(SKEncodedImageFormat.Jpeg, "image/jpeg")]
    [InlineData(SKEncodedImageFormat.Webp, "image/webp")]
    public async Task AceitaFormatosPermitidos(SKEncodedImageFormat formato, string mime)
    {
        using var fluxo = new MemoryStream(Criar(formato));
        var resultado = await new ValidadorImagemAssistente().ValidarAsync(fluxo);
        Assert.Equal(mime, resultado.Formato);
        Assert.Equal(32, resultado.Largura);
        Assert.Equal(48, resultado.Altura);
        Assert.Equal(64, resultado.Sha256.Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    [InlineData(5 * 1024 * 1024 + 1)]
    public async Task RejeitaConteudoInvalido(int tamanho)
    {
        using var fluxo = new MemoryStream(new byte[tamanho]);
        await Assert.ThrowsAsync<InvalidDataException>(() => new ValidadorImagemAssistente().ValidarAsync(fluxo));
    }

    [Fact]
    public async Task RejeitaDimensaoExcessiva()
    {
        using var fluxo = new MemoryStream(Criar(SKEncodedImageFormat.Png, 8193, 1));
        await Assert.ThrowsAsync<InvalidDataException>(() => new ValidadorImagemAssistente().ValidarAsync(fluxo));
    }

    [Fact]
    public async Task HashIgualParaArquivoIdentico()
    {
        var bytes = Criar(SKEncodedImageFormat.Png);
        var servico = new ValidadorImagemAssistente();
        using var a = new MemoryStream(bytes);
        using var b = new MemoryStream(bytes);
        Assert.Equal((await servico.ValidarAsync(a)).Sha256, (await servico.ValidarAsync(b)).Sha256);
    }

    [Fact]
    public async Task RespeitaCancelamento()
    {
        using var fluxo = new MemoryStream(Criar(SKEncodedImageFormat.Png));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ValidadorImagemAssistente().ValidarAsync(fluxo, new CancellationToken(true)));
    }
}
