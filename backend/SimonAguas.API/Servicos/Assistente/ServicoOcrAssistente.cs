using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace SimonAguas.API.Servicos.Assistente;

public sealed record ResultadoOcrAssistente(
    string Texto,
    ImagemValidadaAssistente Imagem);

public sealed class ServicoOcrAssistente
{
    private static readonly SemaphoreSlim Controle = new(1, 1);

    private readonly ValidadorImagemAssistente _validador = new();

    private const int TempoLimiteSegundos = 30;
    private const int MaximoCaracteres = 20000;

    public async Task<ResultadoOcrAssistente> ExtrairTextoAsync(
        Stream origem,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(origem);

        using var prazo = CancellationTokenSource
            .CreateLinkedTokenSource(cancellationToken);

        prazo.CancelAfter(
            TimeSpan.FromSeconds(TempoLimiteSegundos));

        var token = prazo.Token;

        await Controle.WaitAsync(token);

        var bytes = new byte[
            ValidadorImagemAssistente.MaximoBytes + 1];

        try
        {
            int total = 0;

            while (total < bytes.Length)
            {
                int lidos = await origem.ReadAsync(
                    bytes.AsMemory(total, bytes.Length - total),
                    token);

                if (lidos == 0)
                    break;

                total += lidos;
            }

            using var fluxo = new MemoryStream(
                bytes, 0, total, false);

            var imagem = await _validador.ValidarAsync(
                fluxo, token);

            var texto = await ExecutarTesseractAsync(
                bytes.AsMemory(0, total), token);

            return new ResultadoOcrAssistente(
                texto, imagem);
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(
                "O processamento da imagem excedeu o tempo limite.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            Controle.Release();
        }
    }

    private static async Task<string> ExecutarTesseractAsync(
        ReadOnlyMemory<byte> imagem,
        CancellationToken cancellationToken)
    {
        var configuracao = new ProcessStartInfo
        {
            FileName = "tesseract",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        configuracao.ArgumentList.Add("stdin");
        configuracao.ArgumentList.Add("stdout");

        configuracao.ArgumentList.Add("-l");
        configuracao.ArgumentList.Add("por");

        configuracao.ArgumentList.Add("--psm");
        configuracao.ArgumentList.Add("6");

        configuracao.Environment["OMP_THREAD_LIMIT"] = "1";

        if (OperatingSystem.IsWindows())
        {
            var pastaIdiomas = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.UserProfile),
                "Tesseract",
                "tessdata");

            configuracao.ArgumentList.Add("--tessdata-dir");
            configuracao.ArgumentList.Add(pastaIdiomas);
        }

        using var processo = new Process
        {
            StartInfo = configuracao
        };

        cancellationToken.ThrowIfCancellationRequested();

        if (!processo.Start())
        {
            throw new InvalidOperationException(
                "Não foi possível iniciar o OCR.");
        }

        try
        {
            var leituraTexto = LerSaidaAsync(
                processo.StandardOutput,
                MaximoCaracteres,
                cancellationToken);

            var leituraErros = processo.StandardError
                .BaseStream.CopyToAsync(
                    Stream.Null, cancellationToken);

            await processo.StandardInput.BaseStream
                .WriteAsync(imagem, cancellationToken);

            await processo.StandardInput.BaseStream
                .FlushAsync(cancellationToken);

            processo.StandardInput.Close();

            await processo.WaitForExitAsync(
                cancellationToken);

            var texto = (await leituraTexto).Trim();

            await leituraErros;

            if (processo.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    "Não foi possível extrair o texto da imagem.");
            }

            if (string.IsNullOrWhiteSpace(texto))
            {
                throw new InvalidDataException(
                    "Nenhum texto foi identificado na imagem.");
            }

            return texto;
        }
        finally
        {
            if (!processo.HasExited)
            {
                processo.Kill(entireProcessTree: true);
                await processo.WaitForExitAsync();
            }
        }
    }

    private static async Task<string> LerSaidaAsync(
        StreamReader leitor,
        int limite,
        CancellationToken cancellationToken)
    {
        var resultado = new StringBuilder();
        var buffer = new char[1024];
        bool excedeuLimite = false;

        try
        {
            int lidos;

            while ((lidos = await leitor.ReadAsync(
                buffer.AsMemory(),
                cancellationToken)) > 0)
            {
                if (resultado.Length + lidos > limite)
                {
                    excedeuLimite = true;
                }

                if (!excedeuLimite)
                    resultado.Append(buffer, 0, lidos);
            }

            if (excedeuLimite)
            {
                throw new InvalidDataException(
                    "O texto extraído excede o limite permitido.");
            }

            return resultado.ToString();
        }
        finally
        {
            Array.Clear(buffer);
            resultado.Clear();
        }
    }
}
