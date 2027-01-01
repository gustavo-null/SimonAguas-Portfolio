using SimonAguas.API.Servicos.Assistente;
using SkiaSharp;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public class ServicoOcrAssistenteTestes
{
    [Fact]
    public async Task RejeitaImagemVazia()
    {
        using var fluxo = new MemoryStream();

        await Assert.ThrowsAsync<InvalidDataException>(
            () => new ServicoOcrAssistente()
                .ExtrairTextoAsync(fluxo));
    }

    [Fact]
    public async Task RejeitaImagemInvalida()
    {
        using var fluxo = new MemoryStream(new byte[100]);

        await Assert.ThrowsAsync<InvalidDataException>(
            () => new ServicoOcrAssistente()
                .ExtrairTextoAsync(fluxo));
    }

    [Fact]
    public async Task RespeitaCancelamento()
    {
        using var fluxo = new MemoryStream();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new ServicoOcrAssistente()
                .ExtrairTextoAsync(
                    fluxo, new CancellationToken(true)));
    }

    [Fact]
    [Trait("Categoria", "OCRLocal")]
    public async Task ExtraiTextoEmPortugues()
    {
        using var bitmap = new SKBitmap(1200, 350);
        using var canvas = new SKCanvas(bitmap);

        canvas.Clear(SKColors.White);

        using var fonte = new SKFont(
            SKTypeface.Default, 48);

        using var pintura = new SKPaint
        {
            Color = SKColors.Black,
            IsAntialias = true
        };

        canvas.DrawText(
            "Bom dia, quero duas aguas.",
            40, 90, SKTextAlign.Left, fonte, pintura);

        canvas.DrawText(
            "Demoagua de troca.",
            40, 170, SKTextAlign.Left, fonte, pintura);

        canvas.DrawText(
            "Vou pagar no Pix.",
            40, 250, SKTextAlign.Left, fonte, pintura);

        canvas.Flush();

        using var imagem = SKImage.FromBitmap(bitmap);

        using var dados = imagem.Encode(
            SKEncodedImageFormat.Png, 100);

        using var fluxo = new MemoryStream(
            dados.ToArray());

        var resultado = await new ServicoOcrAssistente()
            .ExtrairTextoAsync(fluxo);

        var texto = resultado.Texto.ToLowerInvariant();

        Assert.Contains("duas", texto);
        Assert.Contains("troca", texto);
        Assert.Contains("pix", texto);

        Assert.Equal(
            "image/png", resultado.Imagem.Formato);
    }
}
