using SimonAguas.API.Dados;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.ComponentModel.DataAnnotations;

namespace SimonAguas.API.Controllers;

[ApiController]
[Route("api/autenticacao")]
public class AutenticacaoController(SignInManager<IdentityUser> acesso,
    IAntiforgery protecao, SimonAguasContexto banco, UsuariosAutorizados autorizados) : ControllerBase
{
    [AllowAnonymous]
    [PermitirSenhaTemporaria]
    [HttpGet("csrf")]
    public IActionResult Token()
    {
        var tokens = protecao.GetAndStoreTokens(HttpContext);
        return Ok(new { token = tokens.RequestToken });
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [Consumes("application/json")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Entrar(LoginDto dados)
    {
        var nome = dados.Usuario.Trim().ToLowerInvariant();
        if (!autorizados.Permitido(nome))
            return Unauthorized(new { mensagem = "Não foi possível entrar." });

        var resultado = await acesso.PasswordSignInAsync(
            nome, dados.Senha,
            isPersistent: false, lockoutOnFailure: true);

        if (!resultado.Succeeded)
            return Unauthorized(new { mensagem = "Não foi possível entrar." });

        return NoContent();
    }

    [Authorize]
    [PermitirSenhaTemporaria]
    [HttpPost("alterar-senha")]
    [Consumes("application/json")]
    [EnableRateLimiting("alterar-senha")]
    public async Task<IActionResult> AlterarSenha(AlterarSenhaDto dados)
    {
        var usuarios = acesso.UserManager;
        var usuario = await usuarios.GetUserAsync(User);
        if (usuario is null)
            return Unauthorized();

        if (string.Equals(dados.SenhaAtual, dados.NovaSenha, StringComparison.Ordinal))
            return BadRequest(new { mensagem = "Escolha uma senha diferente da atual." });

        // O Identity aplica o mesmo bloqueio por falhas usado no login.
        var verificacao = await acesso.CheckPasswordSignInAsync(
            usuario, dados.SenhaAtual, lockoutOnFailure: true);

        if (!verificacao.Succeeded)
            return BadRequest(new { mensagem = "Não foi possível confirmar a senha atual." });

        await using var transacao = await banco.Database.BeginTransactionAsync();
        var resultado = await usuarios.ChangePasswordAsync(
            usuario, dados.SenhaAtual, dados.NovaSenha);

        if (!resultado.Succeeded)
        {
            if (resultado.Errors.Any(e => e.Code == "ConcurrencyFailure"))
                return Conflict(new { mensagem = "A conta foi modificada. Entre novamente." });

            var minimo = usuarios.Options.Password.RequiredLength;
            return BadRequest(new
            {
                mensagem = $"Use de {minimo} a 128 caracteres, com maiúscula, minúscula e número."
            });
        }

        var marcadores = await banco.UserClaims.Where(c => c.UserId == usuario.Id &&
            c.ClaimType == UsuarioInicial.Troca).ToListAsync();
        banco.UserClaims.RemoveRange(marcadores);
        await banco.SaveChangesAsync();
        await transacao.CommitAsync();

        // O próximo acesso exige novo login, inclusive neste dispositivo.
        await acesso.SignOutAsync();
        return NoContent();
    }

    [PermitirSenhaTemporaria]
    [HttpGet("sessao")]
    public async Task<IActionResult> Sessao()
    {
        var ticket = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        return Ok(new
        {
            usuario = User.Identity?.Name,
            trocaObrigatoria = User.HasClaim(UsuarioInicial.Troca, "1"),
            expiraEm = ticket.Properties?.ExpiresUtc
        });
    }

    [PermitirSenhaTemporaria]
    [HttpPost("logout")]
    public async Task<IActionResult> Sair()
    {
        await acesso.SignOutAsync();
        return NoContent();
    }

    public sealed class AlterarSenhaDto
    {
        [Required(ErrorMessage = "Informe a senha atual.")]
        [MaxLength(128, ErrorMessage = "A senha atual deve ter até 128 caracteres.")]
        public string SenhaAtual { get; set; } = "";

        [Required(ErrorMessage = "Informe a nova senha.")]
        [MaxLength(128, ErrorMessage = "A nova senha deve ter até 128 caracteres.")]
        public string NovaSenha { get; set; } = "";

        [Required(ErrorMessage = "Confirme a nova senha.")]
        [MaxLength(128, ErrorMessage = "A confirmação deve ter até 128 caracteres.")]
        [Compare(nameof(NovaSenha), ErrorMessage = "A confirmação não confere.")]
        public string ConfirmacaoNovaSenha { get; set; } = "";
    }

    public sealed class LoginDto
    {
        [Required, MaxLength(256)]
        public string Usuario { get; set; } = "";

        [Required, MaxLength(128)]
        public string Senha { get; set; } = "";
    }
}
