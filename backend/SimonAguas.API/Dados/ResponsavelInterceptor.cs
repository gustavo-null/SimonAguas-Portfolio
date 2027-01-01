using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Dados;

// Identifica quem enviou a operação ao servidor, inclusive na sincronização.
// A origem é a sessão autenticada. O JSON enviado pelo celular não decide a autoria.
public sealed class ResponsavelInterceptor(IHttpContextAccessor acesso) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData, InterceptionResult<int> result)
    {
        Registrar(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Registrar(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Registrar(DbContext? banco)
    {
        if (banco is null) return;
        foreach (var entrada in banco.ChangeTracker.Entries().ToList())
        {
            if (entrada.Entity is not (Venda or Pagamento or Despesa or MovimentacaoEstoque
                or EmprestimoGarrafao or DevolucaoGarrafao))
                continue;

            if (entrada.State == EntityState.Modified)
            {
                entrada.Property(nameof(Venda.ResponsavelId)).IsModified = false;
                entrada.Property(nameof(Venda.RegistradoPor)).IsModified = false;
                continue;
            }
            if (entrada.State != EntityState.Added) continue;

            var usuario = acesso.HttpContext?.User;
            var nome = usuario?.Identity?.Name;
            var id = usuario?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (usuario?.Identity?.IsAuthenticated != true ||
                string.IsNullOrWhiteSpace(nome) || string.IsNullOrWhiteSpace(id))
                throw new InvalidOperationException("Operação sem responsável autenticado.");

            entrada.Property(nameof(Venda.ResponsavelId)).CurrentValue = id;
            entrada.Property(nameof(Venda.RegistradoPor)).CurrentValue = nome;
        }
    }
}

