namespace SimonAguas.API.Servicos.Assistente;

public interface IServicoInteligenciaArtificial
{
    Task<string> GerarRespostaAsync(
        string instrucao,
        string mensagem,
        CancellationToken cancellationToken = default,
        bool retornarJson = false);
}