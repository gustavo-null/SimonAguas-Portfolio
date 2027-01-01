using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Clientes;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos;

// Único caminho de criação, usado pelo cadastro convencional e pelo assistente.
public sealed class ClienteCadastroServico(SimonAguasContexto contexto)
{
    public async Task<(Cliente? Cliente, string? Erro, bool JaExistia)> CriarAsync(
        CriarClienteDto dto, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        if (!Validator.TryValidateObject(dto, new ValidationContext(dto), null, true) ||
            string.IsNullOrWhiteSpace(dto.Nome))
            return (null, "Confira os dados do cliente.", false);
        if (dto.IdSincronizacao == Guid.Empty)
            return (null, "Identificador de sincronização inválido.", false);

        var id = dto.IdSincronizacao ?? Guid.NewGuid();
        var existente = await contexto.Clientes.AsNoTracking()
            .FirstOrDefaultAsync(c => c.IdSincronizacao == id, token);
        if (existente is not null)
            return (existente, null, true);

        var cliente = new Cliente
        {
            IdSincronizacao = id,
            Nome = dto.Nome.Trim(),
            Telefone = dto.Telefone?.Trim(),
            Endereco = dto.Endereco?.Trim(),
            PontoReferencia = dto.PontoReferencia?.Trim(),
            Ativo = true,
            DataCadastro = DateTime.UtcNow
        };
        contexto.Clientes.Add(cliente);
        try
        {
            await contexto.SaveChangesAsync(token);
        }
        catch (DbUpdateException) when (contexto.Database.CurrentTransaction is null)
        {
            // Compatibilidade com o reenvio do cadastro convencional.
            contexto.Entry(cliente).State = EntityState.Detached;
            existente = await contexto.Clientes.AsNoTracking()
                .FirstOrDefaultAsync(c => c.IdSincronizacao == id, token);
            if (existente is not null)
                return (existente, null, true);
            throw;
        }
        // Se houver uma transação externa, o chamador é responsável pelo commit.
        return (cliente, null, false);
    }
}
