using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace SimonAguas.API.Servicos.Assistente;

// Ativação exclusivamente no servidor. Development mantém o fluxo de testes.
// Production requer consentimento do administrador; ambientes desconhecidos
// permanecem bloqueados. Não substitui autenticação ou autorização.
public sealed class ConfiguracaoAcessoAssistente
{
    public const string Secao = "Assistente";
    public bool HabilitadoEmProducao { get; set; }

    public static bool Permitido(IWebHostEnvironment ambiente,
        IOptions<ConfiguracaoAcessoAssistente>? configuracao)
        => ambiente.IsDevelopment() ||
           (ambiente.IsProduction() && configuracao?.Value.HabilitadoEmProducao == true);
}
