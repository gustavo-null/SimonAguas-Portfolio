using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Text;

namespace SimonAguas.API.Dados;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class PermitirSenhaTemporariaAttribute : Attribute { }

internal static class UsuarioInicial
{
    internal const string Troca = "SimonAguas:TrocaObrigatoria";

    internal static async Task ExecutarAsync(UserManager<IdentityUser> usuarios,
        SimonAguasContexto banco, string nome, bool recuperar, string ambiente, UsuariosAutorizados autorizados)
    {
        if (!autorizados.Permitido(nome) || Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            Falha("Use uma conta válida e um terminal interativo.");
            return;
        }
        var usuario = await usuarios.FindByNameAsync(nome);
        if (recuperar && usuario is null)
        {
            Falha("Conta não encontrada.");
            return;
        }
        if (!recuperar && usuario is not null)
        {
            Falha("Conta já cadastrada. Nenhuma alteração realizada.");
            return;
        }

        Console.WriteLine($"Ambiente {ambiente} | Banco {banco.Database.GetDbConnection().Database} | Conta {nome}");
        if (recuperar)
        {
            Console.WriteLine("A recuperação revoga as sessões e remove o bloqueio desta conta.");
            Console.Write("Digite RECUPERAR para confirmar ou Enter para cancelar: ");
            if (Console.ReadLine() != "RECUPERAR")
            {
                Console.WriteLine("Recuperação cancelada.");
                return;
            }
        }

        int minimo = usuarios.Options.Password.RequiredLength;
        Console.WriteLine($"Use de {minimo} a 128 caracteres, com maiúscula, minúscula e número. A digitação fica oculta.");
        var senha = LerSenha("Senha temporária: ");
        if (senha.Length < minimo || senha.Length > 128 || senha != LerSenha("Repita: "))
        {
            Falha("Tamanho inválido ou senhas diferentes.");
            return;
        }

        // Gravar a senha e a obrigação de troca na mesma transação.
        await using var transacao = await banco.Database.BeginTransactionAsync();
        IdentityResult resultado;
        if (usuario is null)
        {
            usuario = new IdentityUser { UserName = nome, LockoutEnabled = true };
            resultado = await usuarios.CreateAsync(usuario, senha);
        }
        else
        {
            if (usuario.PasswordHash is string hash &&
                usuarios.PasswordHasher.VerifyHashedPassword(usuario, hash, senha)
                    != PasswordVerificationResult.Failed)
            {
                Falha("Escolha uma senha diferente da atual.");
                return;
            }
            var token = await usuarios.GeneratePasswordResetTokenAsync(usuario);
            usuario.AccessFailedCount = 0;
            usuario.LockoutEnd = null;
            resultado = await usuarios.ResetPasswordAsync(usuario, token, senha);
        }
        if (!resultado.Succeeded)
        {
            Falha("Operação cancelada. " + string.Join(", ", resultado.Errors.Select(e => e.Code)));
            return;
        }

        if (!await banco.UserClaims.AnyAsync(c => c.UserId == usuario.Id &&
            c.ClaimType == Troca && c.ClaimValue == "1"))
        {
            banco.UserClaims.Add(new IdentityUserClaim<string>
                { UserId = usuario.Id, ClaimType = Troca, ClaimValue = "1" });
            await banco.SaveChangesAsync();
        }
        await transacao.CommitAsync();
        Console.WriteLine($"Conta {nome} com senha temporária. Troca obrigatória ao entrar.");
    }

    private static void Falha(string mensagem)
    {
        Console.Error.WriteLine(mensagem);
        Environment.ExitCode = 1;
    }

    private static string LerSenha(string mensagem)
    {
        Console.Write(mensagem);
        var texto = new StringBuilder();
        while (true)
        {
            var tecla = Console.ReadKey(intercept: true);
            if (tecla.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return texto.ToString();
            }
            if (tecla.Key == ConsoleKey.Backspace && texto.Length > 0)
                texto.Length--;
            else if (!char.IsControl(tecla.KeyChar))
                texto.Append(tecla.KeyChar);
        }
    }
}
