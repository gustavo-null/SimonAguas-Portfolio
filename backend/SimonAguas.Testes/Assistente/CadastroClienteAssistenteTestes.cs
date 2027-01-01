using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class CadastroClienteAssistenteTestes
{
    [Fact]
    public void PreservaDadosExtraidosSemInventarReferencia()
    {
        var pedido = new InterpretacaoPedidoDto
        {
            Cliente = "Luiza Fictícia", Telefone = "(88) 90000-0002",
            Endereco = "Rua Fictícia 8", ModalidadeRecebimento = "entrega"
        };
        var dados = CadastroClienteAssistenteServico.Criar(pedido);
        Assert.Equal(pedido.Cliente, dados.Nome);
        Assert.Equal(pedido.Telefone, dados.Telefone);
        Assert.Equal(pedido.Endereco, dados.Endereco);
        Assert.Null(dados.PontoReferencia);
        Assert.True(dados.Entrega == true);
    }

    [Fact]
    public void DadosManuaisTemPrioridadeSemAlterarInterpretacao()
    {
        var pedido = new InterpretacaoPedidoDto { Cliente = "Original", Telefone = null };
        var dados = CadastroClienteAssistenteServico.Criar(pedido, "Maria", "88900000009");
        Assert.Equal("Maria", dados.Nome);
        Assert.Equal("88900000009", dados.Telefone);
        Assert.Equal("Original", pedido.Cliente);
        Assert.Null(dados.Entrega);
    }

    [Fact]
    public async Task NovoClienteRevisadoNaoCriaRegistro()
    {
        await using var banco = Banco();
        var r = await Servico(banco).RevisarAsync(Novo());
        Assert.True(r.RevisaoCompleta);
        Assert.False(r.PodeCadastrar);
        Assert.Equal("nao_encontrado", r.Busca?.Situacao);
        Assert.Equal("88900000002", r.Dados.Telefone);
        Assert.False(banco.ChangeTracker.HasChanges());
        Assert.Equal(2, await banco.Clientes.CountAsync());
    }

    [Theory]
    [InlineData("João Teste", "88900000001")]
    [InlineData("Joao Teste", null)]
    [InlineData("Joao Tsete", null)]
    [InlineData("Outra Pessoa", "+55 (88) 90000-0001")]
    [InlineData("João Teste", "88900000999")]
    [InlineData("Cadastro Antigo", "88900000003")]
    public async Task PossiveisDuplicadosImpedemFinalizar(string nome, string? telefone)
    {
        await using var banco = Banco();
        var r = await Servico(banco).RevisarAsync(Novo() with { Nome = nome, Telefone = telefone });
        Assert.False(r.RevisaoCompleta);
        Assert.NotNull(r.Busca);
        Assert.NotEmpty(r.Busca!.Candidatos);
        Assert.False(r.PodeCadastrar);
    }

    [Fact]
    public async Task EnderecoCompartilhadoGeraAvisoMasNaoPresumeIdentidade()
    {
        await using var banco = Banco();
        var r = await Servico(banco).RevisarAsync(Novo() with { Endereco = " RUA FICTICIA 1 " });
        Assert.Equal(1, r.CadastrosComMesmoEndereco);
        Assert.True(r.RevisaoCompleta);
        Assert.Contains(r.Avisos, a => a.Contains("mesmo endereço"));
        Assert.Equal("nao_encontrado", r.Busca?.Situacao);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("1")]
    [InlineData("12345")]
    [InlineData("A\nB")]
    public async Task NomeInvalidoBloqueiaRevisao(string nome)
    {
        await using var banco = Banco();
        var r = await Servico(banco).RevisarAsync(Novo() with { Nome = nome });
        Assert.False(r.RevisaoCompleta);
        Assert.Null(r.Busca);
    }

    [Theory]
    [InlineData("900000002")]
    [InlineData("+1 88900000002")]
    [InlineData("88900A00002")]
    public async Task TelefoneIncompletoOuInvalidoNaoECompletado(string telefone)
    {
        await using var banco = Banco();
        var r = await Servico(banco).RevisarAsync(Novo() with { Telefone = telefone });
        Assert.False(r.RevisaoCompleta);
        Assert.Null(r.Busca);
    }

    [Fact]
    public async Task TelefoneOpcionalGeraAviso()
    {
        await using var banco = Banco();
        var r = await Servico(banco).RevisarAsync(Novo() with { Telefone = null });
        Assert.True(r.RevisaoCompleta);
        Assert.Contains(r.Avisos, a => a.Contains("Telefone não informado"));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(null, false)]
    public async Task EnderecoDependeDoRecebimento(bool? entrega, bool completa)
    {
        await using var banco = Banco();
        var r = await Servico(banco).RevisarAsync(Novo() with { Entrega = entrega, Endereco = null });
        Assert.Equal(completa, r.RevisaoCompleta);
    }

    [Fact]
    public async Task RespeitaLimitesDosCampos()
    {
        await using var banco = Banco();
        var r = await Servico(banco).RevisarAsync(Novo() with
        {
            Nome = new string('A', 101),
            Endereco = new string('B', 251),
            PontoReferencia = new string('C', 251)
        });
        Assert.Equal(3, r.Pendencias.Count);
    }

    [Fact]
    public async Task NovaBuscaDetectaClienteCriadoDepoisDaPrimeiraRevisao()
    {
        await using var banco = Banco();
        var servico = Servico(banco);
        Assert.True((await servico.RevisarAsync(Novo())).RevisaoCompleta);
        banco.Clientes.Add(new Cliente
        {
            Nome = Novo().Nome!, Telefone = "88900000002", Ativo = true,
            IdSincronizacao = Guid.NewGuid()
        });
        await banco.SaveChangesAsync();
        banco.ChangeTracker.Clear();
        Assert.False((await servico.RevisarAsync(Novo())).RevisaoCompleta);
    }

    private static RascunhoClienteAssistenteDto Novo() =>
        new("Luiza Fictícia", "+55 (88) 90000-0002", "Rua Fictícia 8", "Ao lado da praça", true);

    private static CadastroClienteAssistenteServico Servico(SimonAguasContexto banco) =>
        new(banco, new ConsultaClienteAssistenteServico(banco));

    private static SimonAguasContexto Banco()
    {
        var opcoes = new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var banco = new SimonAguasContexto(opcoes);
        banco.Database.EnsureCreated();
        banco.Clientes.AddRange(
            new Cliente { Id = 1, Nome = "João Teste", Telefone = "88900000001",
                Endereco = "Rua Fictícia 1", Ativo = true, IdSincronizacao = Guid.NewGuid() },
            new Cliente { Id = 2, Nome = "Cadastro Antigo", Telefone = "88900000003",
                Endereco = "Rua Fictícia 2", Ativo = false, IdSincronizacao = Guid.NewGuid() }
        );
        banco.SaveChanges();
        banco.ChangeTracker.Clear();
        return banco;
    }
}
