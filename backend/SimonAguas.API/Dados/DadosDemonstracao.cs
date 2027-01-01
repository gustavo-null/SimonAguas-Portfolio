using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Dados;

public static class DadosDemonstracao
{
    public static async Task<bool> CriarAsync(SimonAguasContexto banco)
    {
        // Não substitui cadastros. Execute apenas uma vez, antes de iniciar a API.
        if (await banco.Clientes.AnyAsync() || await banco.Produtos.AnyAsync() ||
            await banco.CategoriasDespesa.AnyAsync())
            return false;

        banco.Clientes.AddRange(
            new Cliente { IdSincronizacao = Guid.NewGuid(), Nome = "Cliente Demonstração 01", Endereco = "Rua Exemplo, 101" },
            new Cliente { IdSincronizacao = Guid.NewGuid(), Nome = "Cliente Demonstração 02", Endereco = "Rua Modelo, 202" });
        banco.Produtos.AddRange(
            new Produto { IdSincronizacao = Guid.NewGuid(), Nome = "Demoágua", PrecoTroca = 8.50m, PrecoCompleto = 28m, ControlaEstoque = false },
            new Produto { IdSincronizacao = Guid.NewGuid(), Nome = "Testeágua", PrecoTroca = 9.50m, PrecoCompleto = 30m, ControlaEstoque = true });
        foreach (var nome in new[] { "Compra de água", "Combustível", "Manutenção" })
            banco.CategoriasDespesa.Add(new CategoriaDespesa { IdSincronizacao = Guid.NewGuid(), Nome = nome });
        // Uma chamada SaveChanges: o provedor relacional usa transação para a carga.
        await banco.SaveChangesAsync();
        return true;
    }
}
