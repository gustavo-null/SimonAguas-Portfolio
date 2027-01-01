using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class ConsultaClienteAssistenteTestes
{
    [Fact]
    public async Task NomeExato_IgnoraAcentosMaiusculasEFormatacao()
    {
        await using var banco = CriarBanco(Cliente(1, "José da Oficina"));
        var resultado = await new ConsultaClienteAssistenteServico(banco)
            .BuscarAsync("  JOSE DA OFICINA! ", null);

        Assert.Equal("candidato_unico", resultado.Situacao);
        Assert.True(resultado.RequerConfirmacao);
        var candidato = Assert.Single(resultado.Candidatos);
        Assert.Equal(1, candidato.Id);
        Assert.Equal("nome_exato", candidato.Correspondencia);
    }

    [Fact]
    public async Task ApelidoCadastrado_PermiteBuscaPorTokenCompleto()
    {
        await using var banco = CriarBanco(Cliente(1, "Zé da Oficina"));
        var resultado = await Buscar(banco, "Ze");
        Assert.Equal("candidato_unico", resultado.Situacao);
        Assert.Equal("nome_parcial", Assert.Single(resultado.Candidatos).Correspondencia);
    }

    [Fact]
    public async Task NomeIncompleto_PermiteConfirmacaoSemEscolherSozinho()
    {
        await using var banco = CriarBanco(Cliente(1, "Maria Aparecida Silva"));
        var resultado = await Buscar(banco, "Maria Sil");
        Assert.Equal("candidato_unico", resultado.Situacao);
        Assert.True(resultado.RequerConfirmacao);
        Assert.Equal(1, Assert.Single(resultado.Candidatos).Id);
    }

    [Fact]
    public async Task ErroDeDigitacao_EncontraNomeSemelhante()
    {
        await using var banco = CriarBanco(Cliente(1, "Fernanda Lima"));
        var resultado = await Buscar(banco, "Frenanda Lima");
        Assert.Equal("candidato_unico", resultado.Situacao);
        Assert.Equal("nome_semelhante", Assert.Single(resultado.Candidatos).Correspondencia);
    }

    [Fact]
    public async Task NomesComuns_DevemApresentarAlternativas()
    {
        await using var banco = CriarBanco(
            Cliente(1, "João"), Cliente(2, "João Almeida"), Cliente(3, "João Silva"));
        var resultado = await Buscar(banco, "Joao");
        Assert.Equal("ambiguo", resultado.Situacao);
        Assert.Equal(3, resultado.TotalCandidatos);
    }

    [Fact]
    public async Task TelefoneComCodigoDoPais_IdentificaCadastroEMascaraNumero()
    {
        await using var banco = CriarBanco(Cliente(1, "Cliente Teste", "(88) 90000-0001"));
        var resultado = await Buscar(banco, null, "+55 88 90000-0001");
        Assert.Equal("candidato_unico", resultado.Situacao);
        var candidato = Assert.Single(resultado.Candidatos);
        Assert.Equal("telefone_exato", candidato.Correspondencia);
        Assert.Equal("•••• 0001", candidato.TelefoneMascarado);
    }

    [Fact]
    public async Task DuasPessoasComMesmoNome_TelefoneCompletoAjudaADistinguir()
    {
        await using var banco = CriarBanco(
            Cliente(1, "Maria Silva", "88900000001"),
            Cliente(2, "Maria Silva", "88900000002"));
        var resultado = await Buscar(banco, "Maria Silva", "88900000002");
        Assert.Equal("candidato_unico", resultado.Situacao);
        Assert.Equal(2, Assert.Single(resultado.Candidatos).Id);
        Assert.True(resultado.RequerConfirmacao);
    }

    [Fact]
    public async Task TelefoneCompartilhado_NaoEscolheAutomaticamente()
    {
        await using var banco = CriarBanco(
            Cliente(1, "João Teste", "88900000001"),
            Cliente(2, "Maria Teste", "88900000001"));
        var resultado = await Buscar(banco, "João Teste", "88900000001");
        Assert.Equal("ambiguo", resultado.Situacao);
        Assert.Equal(2, resultado.TotalCandidatos);
    }

    [Fact]
    public async Task NomeETelefoneDePessoasDiferentes_SinalizaConflito()
    {
        await using var banco = CriarBanco(
            Cliente(1, "João Silva", "88900000001"),
            Cliente(2, "Maria Lima", "88900000002"));
        var resultado = await Buscar(banco, "Maria Lima", "88900000001");
        Assert.Equal("conflito", resultado.Situacao);
        Assert.Equal(2, resultado.TotalCandidatos);
    }

    [Fact]
    public async Task NomeExistenteComTelefoneNovo_PedeRevisao()
    {
        await using var banco = CriarBanco(Cliente(1, "João Silva", "88900000001"));
        var resultado = await Buscar(banco, "João Silva", "88900000002");
        Assert.Equal("conflito", resultado.Situacao);
        Assert.Single(resultado.Candidatos);
    }

    [Theory]
    [InlineData("90000-0001")]
    [InlineData("0001")]
    [InlineData("+1 555 123 4567")]
    [InlineData("telefone 88900000001")]
    public async Task TelefoneIncompletoOuInvalido_NaoTentaAdivinhar(string telefone)
    {
        await using var banco = CriarBanco(Cliente(1, "Cliente Teste", "88900000001"));
        var resultado = await Buscar(banco, null, telefone);
        Assert.Equal("dados_invalidos", resultado.Situacao);
        Assert.Empty(resultado.Candidatos);
    }

    [Fact]
    public async Task ClienteInativo_DeveSerSinalizado()
    {
        await using var banco = CriarBanco(Cliente(1, "Carlos Teste", ativo: false));
        var resultado = await Buscar(banco, "Carlos Teste");
        Assert.Equal("cliente_inativo", resultado.Situacao);
        Assert.False(Assert.Single(resultado.Candidatos).Ativo);
        Assert.True(resultado.RequerConfirmacao);
    }

    [Fact]
    public async Task SemIdentificacao_NaoRetornaListaDeClientes()
    {
        await using var banco = CriarBanco(Cliente(1, "Cliente Teste"));
        var resultado = await Buscar(banco, null);
        Assert.Equal("sem_identificacao", resultado.Situacao);
        Assert.Empty(resultado.Candidatos);
    }

    [Fact]
    public async Task NomeDesconhecido_NaoCriaCliente()
    {
        await using var banco = CriarBanco(Cliente(1, "Maria Teste"));
        var resultado = await Buscar(banco, "Roberto da Farmácia");
        Assert.Equal("nao_encontrado", resultado.Situacao);
        Assert.Empty(resultado.Candidatos);
        Assert.Equal(1, await banco.Clientes.CountAsync());
    }

    [Fact]
    public async Task MuitasAlternativas_LimitaExibicaoSemIgnorarAmbiguidade()
    {
        await using var banco = CriarBanco(Enumerable.Range(1, 9)
            .Select(i => Cliente(i, $"Maria Teste {i}")).ToArray());
        var resultado = await Buscar(banco, "Maria");
        Assert.Equal("ambiguo", resultado.Situacao);
        Assert.Equal(9, resultado.TotalCandidatos);
        Assert.Equal(5, resultado.Candidatos.Count);
    }

    [Fact]
    public async Task Interpretacao_NaoMudaDadosDoClienteNemDoPedido()
    {
        await using var banco = CriarBanco(Cliente(1, "Maria Teste", "88900000001"));
        var interpretacao = new InterpretacaoPedidoDto
        {
            Cliente = "Maria Teste",
            Endereco = "Outro endereço fictício",
            UsarEnderecoCadastrado = true
        };

        var resultado = await new ConsultaClienteAssistenteServico(banco).BuscarAsync(interpretacao);
        Assert.Equal("candidato_unico", resultado.Situacao);
        Assert.Equal("Outro endereço fictício", interpretacao.Endereco);
        Assert.Equal("Endereço fictício", (await banco.Clientes.AsNoTracking().SingleAsync()).Endereco);
        Assert.False(banco.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task Cancelamento_DeveInterromperBusca()
    {
        await using var banco = CriarBanco(Cliente(1, "Maria Teste"));
        using var cancelamento = new CancellationTokenSource();
        cancelamento.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ConsultaClienteAssistenteServico(banco)
                .BuscarAsync("Maria Teste", null, cancelamento.Token));
    }

    private static Task<ResultadoBuscaClienteDto> Buscar(
        SimonAguasContexto banco, string? nome, string? telefone = null) =>
        new ConsultaClienteAssistenteServico(banco).BuscarAsync(nome, telefone);

    private static Cliente Cliente(int id, string nome, string? telefone = null, bool ativo = true) =>
        new()
        {
            Id = id,
            IdSincronizacao = Guid.NewGuid(),
            Nome = nome,
            Telefone = telefone,
            Ativo = ativo,
            Endereco = "Endereço fictício"
        };

    private static SimonAguasContexto CriarBanco(params Cliente[] clientes)
    {
        var opcoes = new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var banco = new SimonAguasContexto(opcoes);
        banco.Database.EnsureCreated();
        banco.Clientes.AddRange(clientes);
        banco.SaveChanges();
        banco.ChangeTracker.Clear();
        return banco;
    }
}
