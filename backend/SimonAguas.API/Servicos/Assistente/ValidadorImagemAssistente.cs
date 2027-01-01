using System.Security.Cryptography;
using SkiaSharp;

namespace SimonAguas.API.Servicos.Assistente;

public sealed record ImagemValidadaAssistente(string Formato, int Largura, int Altura, string Sha256);

// Validação local: não grava arquivos, não consulta o banco e não chama a IA.
public sealed class ValidadorImagemAssistente
{
    public const int MaximoBytes = 5 * 1024 * 1024;
    public const int MaximoDimensao = 8192;
    public const long MaximoPixels = 16_000_000;

    public async Task<ImagemValidadaAssistente> ValidarAsync(Stream origem, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(origem);
        // Buffer limitado, inclusive para streams sem Length.
        var bytes = new byte[MaximoBytes + 1];
        try
        {
            int total = 0;
            while (total < bytes.Length)
            {
                int lidos = await origem.ReadAsync(bytes.AsMemory(total, bytes.Length - total), cancellationToken);
                if (lidos == 0) break;
                total += lidos;
            }
            if (total == 0 || total > MaximoBytes)
                throw new InvalidDataException("Imagem vazia ou acima de 5 MB.");
            cancellationToken.ThrowIfCancellationRequested();
            using var fluxo = new MemoryStream(bytes, 0, total, false);
            using var codec = SKCodec.Create(fluxo);
            if (codec is null) throw new InvalidDataException("Imagem inválida.");
            string formato = codec.EncodedFormat switch
            {
                SKEncodedImageFormat.Png => "image/png",
                SKEncodedImageFormat.Jpeg => "image/jpeg",
                SKEncodedImageFormat.Webp => "image/webp",
                _ => throw new InvalidDataException("Formato não permitido.")
            };
            var info = codec.Info;
            if (info.Width <= 0 || info.Height <= 0 || info.Width > MaximoDimensao ||
                info.Height > MaximoDimensao || (long)info.Width * info.Height > MaximoPixels)
                throw new InvalidDataException("Dimensões da imagem acima do limite.");
            if (codec.FrameCount > 1) throw new InvalidDataException("Imagens animadas não são permitidas.");
            using var bitmap = new SKBitmap(new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
                throw new InvalidDataException("Imagem incompleta ou corrompida.");
            cancellationToken.ThrowIfCancellationRequested();
            return new ImagemValidadaAssistente(formato, info.Width, info.Height,
                Convert.ToHexString(SHA256.HashData(bytes.AsSpan(0, total))));
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}
