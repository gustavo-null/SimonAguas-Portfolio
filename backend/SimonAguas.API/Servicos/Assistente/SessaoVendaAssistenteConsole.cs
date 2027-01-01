using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using SimonAguas.API.Dados;

namespace SimonAguas.API.Servicos.Assistente;

internal static class SessaoVendaAssistenteConsole
{
    internal static async Task<ClaimsPrincipal?> AutenticarAsync(IServiceProvider servicos)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            Console.WriteLine("Use um terminal interativo para autenticar o responsável.");
            return null;
        }

        var autorizados = servicos.GetRequiredService<UsuariosAutorizados>();
        Console.Write("Usuário do sistema local: ");
        var nome = Console.ReadLine()?.Trim().ToLowerInvariant();
        if (!autorizados.Permitido(nome))
        {
            Console.WriteLine("Conta não autorizada.");
            return null;
        }

        Console.Write("Senha local (digitação oculta; Esc cancela): ");
        var senha = LerSenha();
        if (senha is null) return null;

        var usuarios = servicos.GetRequiredService<UserManager<IdentityUser>>();
        var login = servicos.GetRequiredService<SignInManager<IdentityUser>>();
        var usuario = await usuarios.FindByNameAsync(nome!);
        if (usuario is null || !autorizados.Permitido(usuario.UserName) ||
            await usuarios.GetTwoFactorEnabledAsync(usuario) ||
            !(await login.CheckPasswordSignInAsync(usuario, senha, lockoutOnFailure: true)).Succeeded)
        {
            Console.WriteLine("Não foi possível autenticar. Verifique a conta, senha ou bloqueio.");
            return null;
        }

        var principal = await login.CreateUserPrincipalAsync(usuario);
        if (principal.Identity?.IsAuthenticated != true ||
            !autorizados.Permitido(principal.Identity.Name) ||
            principal.HasClaim(UsuarioInicial.Troca, "1") ||
            string.IsNullOrWhiteSpace(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value))
        {
            Console.WriteLine("Sessão não autorizada. Se a senha for temporária, troque-a pelo site local.");
            return null;
        }
        return principal;
    }

    private static string? LerSenha()
    {
        var texto = new StringBuilder();
        while (true)
        {
            var tecla = Console.ReadKey(intercept: true);
            if (tecla.Key == ConsoleKey.Escape)
            {
                Console.WriteLine();
                return null;
            }
            if (tecla.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return texto.ToString();
            }
            if (tecla.Key == ConsoleKey.Backspace && texto.Length > 0)
                texto.Length--;
            else if (!char.IsControl(tecla.KeyChar))
            {
                if (texto.Length >= 256)
                {
                    Console.WriteLine();
                    return null;
                }
                texto.Append(tecla.KeyChar);
            }
        }
    }
}
