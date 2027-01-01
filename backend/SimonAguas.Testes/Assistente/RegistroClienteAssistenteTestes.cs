using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Clientes;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class RegistroClienteAssistenteTestes
{
    [Fact]
    public async Task ConfirmacaoCriaClienteETransfereDadosParaVenda()
    {
        await using var banco = Banco();
        var revisao = await Revisao(banco).RevisarAsync(Novo());
        var id = Guid.NewGuid();
        var resposta = await Registro(banco).RegistrarAsync(revisao, id, true);
        Assert.Equal("cadastrado", resposta.Situacao);
        var cliente = Assert.IsType<ClienteConfirmadoDto>(resposta.Cliente);
        Assert.True(cliente.Id > 0);
        Assert.True(cliente.EntregaConfirmada == true);

        var salvo = await banco.Clientes.AsNoTracking().SingleAsync(c => c.IdSincronizacao == id);
        Assert.Equal(cliente.Id, salvo.Id);
        Assert.Equal("88900000002", salvo.Telefone);
        Assert.Equal("Rua Fictícia 8", salvo.Endereco);
        Assert.Equal("Ao lado da praça", salvo.PontoReferencia);
        Assert.True(salvo.Ativo);

        var pedido = new InterpretacaoPedidoDto
        {
            Intencao = "registrar_venda", ModalidadeRecebimento = "entrega",
            Endereco = "Endereço sem revisão"
        };
        var r = MontagemRascunhoVendaServico.Criar(pedido, cliente,
            new(Array.Empty<ItemPreviaAssistenteDto>(), null, 0, Array.Empty<string>()));
        Assert.Equal(salvo.Id, r.Cliente!.Id);
        Assert.True(r.Entrega == true);
        Assert.True(r.RecebimentoConfirmado);
        Assert.Equal(salvo.Endereco, r.Endereco);
        Assert.Null(r.Pagamento);
        Assert.Empty(await banco.Vendas.ToListAsync());
        Assert.Empty(await banco.Pagamentos.ToListAsync());
    }

    [Fact]
    public async Task SemConfirmacaoNaoGrava()
    {
        await using var banco = Banco();
        var revisao = await Revisao(banco).RevisarAsync(Novo());
        var r = await Registro(banco).RegistrarAsync(revisao, Guid.NewGuid(), false);
        Assert.Equal("revisao_pendente", r.Situacao);
        Assert.Null(r.Cliente);
        Assert.Single(await banco.Clientes.ToListAsync());
    }

    [Fact]
    public async Task GuidVazioNaoGrava()
    {
        await using var banco = Banco();
        var revisao = await Revisao(banco).RevisarAsync(Novo());
        Assert.Equal("revisao_pendente",
            (await Registro(banco).RegistrarAsync(revisao, Guid.Empty, true)).Situacao);
        Assert.Single(await banco.Clientes.ToListAsync());
    }

    [Fact]
    public async Task RevisaoIncompletaNaoGrava()
    {
        await using var banco = Banco();
        var revisao = await Revisao(banco).RevisarAsync(Novo() with { Endereco = null });
        var r = await Registro(banco).RegistrarAsync(revisao, Guid.NewGuid(), true);
        Assert.Null(r.Cliente);
        Assert.Single(await banco.Clientes.ToListAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DuplicidadeSurgidaDepoisDaRevisaoImpedeGravacao(bool ativo)
    {
        await using var banco = Banco();
        var revisao = await Revisao(banco).RevisarAsync(Novo());
        banco.Clientes.Add(new Cliente
        {
            Nome = "Outra pessoa", Telefone = "88900000002", Ativo = ativo,
            IdSincronizacao = Guid.NewGuid()
        });
        await banco.SaveChangesAsync();
        banco.ChangeTracker.Clear();

        var resposta = await Registro(banco).RegistrarAsync(revisao, Guid.NewGuid(), true);
        Assert.Equal("cadastro_alterado", resposta.Situacao);
        Assert.Null(resposta.Cliente);
        Assert.Equal(2, await banco.Clientes.CountAsync());
    }

    [Fact]
    public async Task AvisoDeEnderecoNovoExigeOutraRevisao()
    {
        await using var banco = Banco();
        var revisao = await Revisao(banco).RevisarAsync(Novo());
        banco.Clientes.Add(new Cliente
        {
            Nome = "Carlos Morador", Endereco = "Rua Fictícia 8",
            IdSincronizacao = Guid.NewGuid(), Ativo = true
        });
        await banco.SaveChangesAsync();
        banco.ChangeTracker.Clear();
        Assert.Equal("cadastro_alterado",
            (await Registro(banco).RegistrarAsync(revisao, Guid.NewGuid(), true)).Situacao);
        Assert.Equal(2, await banco.Clientes.CountAsync());
    }

    [Fact]
    public async Task ReenvioDaMesmaConfirmacaoRetornaMesmoId()
    {
        await using var banco = Banco();
        var revisao = await Revisao(banco).RevisarAsync(Novo());
        var id = Guid.NewGuid();
        var primeiro = await Registro(banco).RegistrarAsync(revisao, id, true);
        banco.ChangeTracker.Clear();
        var segundo = await Registro(banco).RegistrarAsync(revisao, id, true);
        Assert.Equal("ja_cadastrado", segundo.Situacao);
        Assert.Equal(primeiro.Cliente!.Id, segundo.Cliente!.Id);
        Assert.Equal(2, await banco.Clientes.CountAsync());
    }

    [Fact]
    public async Task ReenvioComDadosDiferentesNaoReaproveitaIdentidade()
    {
        await using var banco = Banco();
        var primeiro = await Revisao(banco).RevisarAsync(Novo());
        var segundo = await Revisao(banco).RevisarAsync(
            new("Carlos Outro", "88900000009", "Rua Fictícia 9", null, true));
        var id = Guid.NewGuid();
        Assert.NotNull((await Registro(banco).RegistrarAsync(primeiro, id, true)).Cliente);
        banco.ChangeTracker.Clear();
        var resultado = await Registro(banco).RegistrarAsync(segundo, id, true);
        Assert.Equal("conflito", resultado.Situacao);
        Assert.Null(resultado.Cliente);
        Assert.Equal(2, await banco.Clientes.CountAsync());
    }

    [Fact]
    public async Task RetiradaConfirmadaNaoLevaEnderecoParaVenda()
    {
        await using var banco = Banco();
        var revisao = await Revisao(banco).RevisarAsync(Novo() with { Entrega = false });
        var resposta = await Registro(banco).RegistrarAsync(revisao, Guid.NewGuid(), true);
        var r = MontagemRascunhoVendaServico.Criar(new() { Intencao = "registrar_venda" },
            resposta.Cliente, new(Array.Empty<ItemPreviaAssistenteDto>(), null, 0, Array.Empty<string>()));
        Assert.True(r.Entrega == false);
        Assert.True(r.RecebimentoConfirmado);
        Assert.Null(r.Endereco);
    }

    [Fact]
    public async Task ClienteExistenteNaoConfirmaAutomaticamenteEnderecoOuEntrega()
    {
        await using var banco = Banco();
        var consulta = new ConsultaClienteAssistenteServico(banco);
        var busca = await consulta.BuscarAsync("João Teste", null);
        var resultado = await consulta.ConfirmarAsync(busca, 1, true);
        var r = MontagemRascunhoVendaServico.Criar(new() { Intencao = "registrar_venda", ModalidadeRecebimento = "entrega" },
            resultado.Cliente, new(Array.Empty<ItemPreviaAssistenteDto>(), null, 0, Array.Empty<string>()));
        Assert.False(r.RecebimentoConfirmado);
        Assert.Null(r.Endereco);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task CadastroOficialValidaNome(string nome)
    {
        await using var banco = Banco();
        var r = await new ClienteCadastroServico(banco).CriarAsync(new() { Nome = nome });
        Assert.NotNull(r.Erro);
        Assert.Null(r.Cliente);
        Assert.Single(await banco.Clientes.ToListAsync());
    }

    [Fact]
    public async Task CadastroOficialValidaLimites()
    {
        await using var banco = Banco();
        var r = await new ClienteCadastroServico(banco).CriarAsync(new()
        {
            Nome = "Nome Válido", Endereco = new string('x', 251)
        });
        Assert.NotNull(r.Erro);
        Assert.Single(await banco.Clientes.ToListAsync());
    }

    [Fact]
    public async Task CadastroOficialReenvioMantemComportamentoAnterior()
    {
        await using var banco = Banco();
        var oficial = new ClienteCadastroServico(banco);
        var dto = new CriarClienteDto { Nome = " Carlos ", IdSincronizacao = Guid.NewGuid() };
        var primeiro = await oficial.CriarAsync(dto);
        banco.ChangeTracker.Clear();
        var segundo = await oficial.CriarAsync(dto);
        Assert.False(primeiro.JaExistia);
        Assert.True(segundo.JaExistia);
        Assert.Equal("Carlos", primeiro.Cliente!.Nome);
        Assert.Equal(primeiro.Cliente.Id, segundo.Cliente!.Id);
        Assert.Equal(2, await banco.Clientes.CountAsync());
    }

    private static RascunhoClienteAssistenteDto Novo() =>
        new("Luiza Fictícia", "+55 (88) 90000-0002", "Rua Fictícia 8", "Ao lado da praça", true);

    private static CadastroClienteAssistenteServico Revisao(SimonAguasContexto b) =>
        new(b, new ConsultaClienteAssistenteServico(b));
    private static RegistroClienteAssistenteServico Registro(SimonAguasContexto b) =>
        new(b, Revisao(b), new ClienteCadastroServico(b));

    private static SimonAguasContexto Banco()
    {
        var opcoes = new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var b = new SimonAguasContexto(opcoes);
        b.Database.EnsureCreated();
        b.Clientes.Add(new Cliente { Id = 1, Nome = "João Teste", Telefone = "88900000001",
            Endereco = "Rua Fictícia 1", Ativo = true, IdSincronizacao = Guid.NewGuid() });
        b.SaveChanges();
        b.ChangeTracker.Clear();
        return b;
    }
}
