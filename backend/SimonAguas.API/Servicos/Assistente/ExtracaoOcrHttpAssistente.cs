namespace SimonAguas.API.Servicos.Assistente;

// Adaptador para o OCR já validado. Permite substituir apenas a extração
// nos testes da rota, sem iniciar Tesseract nem acessar serviços externos.
public interface IExtracaoOcrAssistente
{
    Task<ResultadoOcrAssistente> ExtrairAsync(Stream origem, CancellationToken token);
}

public sealed class ExtracaoOcrHttpAssistente : IExtracaoOcrAssistente
{
    private readonly ServicoOcrAssistente _ocr = new();

    public Task<ResultadoOcrAssistente> ExtrairAsync(Stream origem, CancellationToken token) =>
        _ocr.ExtrairTextoAsync(origem, token);
}
