using Microsoft.Extensions.Options;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

// Recupera vendas persistidas sem repetir operações comerciais.
public sealed class RecuperacaoVendaAssistenteServico(
    SimonAguasContexto banco,
    IHttpContextAccessor acesso,
    SignInManager<IdentityUser> login,
    UserManager<IdentityUser> usuarios,
    IWebHostEnvironment ambiente,
    UsuariosAutorizados autorizados,
    IOptions<ConfiguracaoAcessoAssistente>? acessoAssistente = null)
{
    public async Task<(Venda? Venda, bool Autorizado)> RecuperarAsync(
        Guid idSincronizacao,
        CancellationToken token = default)
    {
        var principal = acesso.HttpContext?.User;

        if (!ConfiguracaoAcessoAssistente.Permitido(ambiente, acessoAssistente) ||
            principal?.Identity?.IsAuthenticated != true ||
            !autorizados.Permitido(principal.Identity.Name) ||
            principal.HasClaim(UsuarioInicial.Troca, "1"))
        {
            return (null, false);
        }

        var responsavelId = principal.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(responsavelId))
        {
            return (null, false);
        }

        var usuario = await login.ValidateSecurityStampAsync(
            principal);

        if (usuario is null ||
            usuario.Id != responsavelId ||
            await usuarios.IsLockedOutAsync(usuario) ||
            (await usuarios.GetClaimsAsync(usuario)).Any(c =>
                c.Type == UsuarioInicial.Troca &&
                c.Value == "1"))
        {
            return (null, false);
        }

        if (idSincronizacao == Guid.Empty)
        {
            return (null, true);
        }

        // Consulta exclusivamente os registros do
        // responsável autenticado, sem alterar o banco.
        var venda = await banco.Vendas
            .AsNoTracking()
            .AsSplitQuery()
            .Include(v => v.Cliente)
            .Include(v => v.Itens)
                .ThenInclude(i => i.Produto)
            .Include(v => v.Pagamentos)
            .Include(v => v.ContaReceber)
            .SingleOrDefaultAsync(v =>
                v.IdSincronizacao == idSincronizacao &&
                v.ResponsavelId == responsavelId,
                token);

        return (venda, true);
    }
}