using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class ConfirmacaoClienteAssistenteTestes
{
    [Fact]
    public async Task ClienteEscolhido_DeveRetornarEnderecoSemAlterarCadastro()
    {
        await using var banco = CriarBanco();
        var servico = new ConsultaClienteAssistenteServico(banco);
        var busca = await servico.BuscarAsync("João Teste", null);
        var resultado = await servico.ConfirmarAsync(busca, 1, true);

        Assert.Equal("confirmado", resultado.Situacao);
        var confirmado = Assert.IsType<SimonAguas.API.DTOs.Assistente.ClienteConfirmadoDto>(resultado.Cliente);
        Assert.Equal(1, confirmado.Id);
        Assert.Equal("Rua Fictícia 1", confirmado.Endereco);
        Assert.Equal("Referência fictícia 1", confirmado.PontoReferencia);
        Assert.False(banco.ChangeTracker.HasChanges());
        Assert.Equal("Rua Fictícia 1", (await banco.Clientes.AsNoTracking()
            .SingleAsync(c => c.Id == 1)).Endereco);
    }

    [Fact]
    public async Task Retirada_NaoPrecisaRetornarEndereco()
    {
        await using var banco = CriarBanco();
        var servico = new ConsultaClienteAssistenteServico(banco);
        var busca = await servico.BuscarAsync("João Teste", null);
        var resultado = await servico.ConfirmarAsync(busca, 1, false);
        Assert.Equal("confirmado", resultado.Situacao);
        Assert.Null(resultado.Cliente!.Endereco);
        Assert.Null(resultado.Cliente.PontoReferencia);
    }

    [Fact]
    public async Task BuscaAmbigua_PermiteEscolhaExplicita()
    {
        await using var banco = CriarBanco();
        var servico = new ConsultaClienteAssistenteServico(banco);
        var busca = await servico.BuscarAsync("Teste", null);
        Assert.Equal("ambiguo", busca.Situacao);
        var resultado = await servico.ConfirmarAsync(busca, 2, true);
        Assert.Equal("confirmado", resultado.Situacao);
        Assert.Equal("Maria Teste", resultado.Cliente!.Nome);
        Assert.Equal("Rua Fictícia 2", resultado.Cliente.Endereco);
    }

    [Fact]
    public async Task IdForaDasSugestoes_NaoRetornaDados()
    {
        await using var banco = CriarBanco();
        var servico = new ConsultaClienteAssistenteServico(banco);
        var busca = await servico.BuscarAsync("João Teste", null);
        var resultado = await servico.ConfirmarAsync(busca, 2, true);
        Assert.Equal("selecao_invalida", resultado.Situacao);
        Assert.Null(resultado.Cliente);
    }

    [Fact]
    public async Task ConflitoDeNomeETelefone_ImpedeConfirmacaoAteEsclarecer()
    {
        await using var banco = CriarBanco();
        var servico = new ConsultaClienteAssistenteServico(banco);
        var busca = await servico.BuscarAsync("Maria Teste", "88900000001");
        Assert.Equal("conflito", busca.Situacao);
        var resultado = await servico.ConfirmarAsync(busca, 1, true);
        Assert.Equal("selecao_invalida", resultado.Situacao);
        Assert.Null(resultado.Cliente);
    }

    [Fact]
    public async Task DesativadoDepoisDaBusca_NaoPodeSerConfirmado()
    {
        await using var banco = CriarBanco();
        var servico = new ConsultaClienteAssistenteServico(banco);
        var busca = await servico.BuscarAsync("João Teste", null);

        var cliente = await banco.Clientes.SingleAsync(c => c.Id == 1);
        cliente.Ativo = false;
        await banco.SaveChangesAsync();

        var resultado = await servico.ConfirmarAsync(busca, 1, true);
        Assert.Equal("cadastro_alterado", resultado.Situacao);
        Assert.Null(resultado.Cliente);
    }

    [Fact]
    public async Task NomeAlteradoDepoisDaBusca_ExigeNovaBusca()
    {
        await using var banco = CriarBanco();
        var servico = new ConsultaClienteAssistenteServico(banco);
        var busca = await servico.BuscarAsync("João Teste", null);
        var cliente = await banco.Clientes.SingleAsync(c => c.Id == 1);
        cliente.Nome = "Outro Teste";
        await banco.SaveChangesAsync();

        var resultado = await servico.ConfirmarAsync(busca, 1, true);
        Assert.Equal("cadastro_alterado", resultado.Situacao);
        Assert.Null(resultado.Cliente);
    }

    [Fact]
    public async Task CadastroSemEndereco_NaoInventaEndereco()
    {
        await using var banco = CriarBanco();
        var cliente = await banco.Clientes.SingleAsync(c => c.Id == 1);
        cliente.Endereco = null;
        cliente.PontoReferencia = null;
        await banco.SaveChangesAsync();

        var servico = new ConsultaClienteAssistenteServico(banco);
        var busca = await servico.BuscarAsync("João Teste", null);
        var resultado = await servico.ConfirmarAsync(busca, 1, true);
        Assert.Equal("confirmado", resultado.Situacao);
        Assert.Null(resultado.Cliente!.Endereco);
    }

    [Fact]
    public async Task Cancelamento_InterrompeConfirmacao()
    {
        await using var banco = CriarBanco();
        var servico = new ConsultaClienteAssistenteServico(banco);
        var busca = await servico.BuscarAsync("João Teste", null);
        using var cancelamento = new CancellationTokenSource();
        cancelamento.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            servico.ConfirmarAsync(busca, 1, true, cancelamento.Token));
    }

    private static SimonAguasContexto CriarBanco()
    {
        var opcoes = new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var banco = new SimonAguasContexto(opcoes);
        banco.Database.EnsureCreated();
        banco.Clientes.AddRange(
            new Cliente
            {
                Id = 1, IdSincronizacao = Guid.NewGuid(), Nome = "João Teste",
                Telefone = "88900000001", Endereco = "Rua Fictícia 1",
                PontoReferencia = "Referência fictícia 1", Ativo = true
            },
            new Cliente
            {
                Id = 2, IdSincronizacao = Guid.NewGuid(), Nome = "Maria Teste",
                Telefone = "88900000002", Endereco = "Rua Fictícia 2",
                PontoReferencia = "Referência fictícia 2", Ativo = true
            });
        banco.SaveChanges();
        banco.ChangeTracker.Clear();
        return banco;
    }
}
