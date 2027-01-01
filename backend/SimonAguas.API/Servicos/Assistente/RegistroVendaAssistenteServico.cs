using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

// Registro de vendas confirmadas pelo console ou pela API.
public sealed class RegistroVendaAssistenteServico(
    VendaServico vendas,
    IHttpContextAccessor acesso,
    SignInManager<IdentityUser> login,
    UserManager<IdentityUser> usuarios,
    IWebHostEnvironment ambiente,
    UsuariosAutorizados autorizados,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null)
{
    internal async Task<(Venda? Venda, string? Erro, bool JaExistia)> RegistrarAsync(
        CriarVendaDto dto,
        ClienteConfirmadoDto confirmado)
    {
        var principal = acesso.HttpContext?.User;

        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente) ||
            principal?.Identity?.IsAuthenticated != true ||
            !autorizados.Permitido(principal.Identity.Name) ||
            principal.HasClaim(UsuarioInicial.Troca, "1"))
        {
            return (null, "Sessão autenticada obrigatória.", false);
        }

        var usuario = await login.ValidateSecurityStampAsync(principal);

        if (usuario is null ||
            await usuarios.IsLockedOutAsync(usuario) ||
            (await usuarios.GetClaimsAsync(usuario)).Any(c =>
                c.Type == UsuarioInicial.Troca && c.Value == "1"))
        {
            return (null,
                "Sessão expirada ou conta bloqueada. Autentique-se novamente.",
                false);
        }

        if (!dto.IdSincronizacao.HasValue ||
            dto.IdSincronizacao == Guid.Empty ||
            dto.ClienteId != confirmado.Id ||
            dto.Itens is null ||
            dto.Itens.Count == 0 ||
            dto.Itens.Any(i => i is null || !i.PrecoUnitarioEsperado.HasValue))
        {
            return (null, "Rascunho de venda inválido.", false);
        }

        // O ResponsavelInterceptor exige identidade autenticada.
        // A transação oficial valida cliente, preços, estoque e contas.
        return await vendas.RegistrarAsync(dto, confirmado);
    }
}