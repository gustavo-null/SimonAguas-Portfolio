using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class FluxoVendaOcrAssistenteTestes
{
    private const string Endereco = "Rua das Flores, 85, perto da praça";
    private const string Mensagem = """
        Oi bom dia, tudo bem?
        Manda duas Demoágua pra mim
        É só a troca da água
        Entrega na Rua das Flores, 85, perto da praça
        Amanhã eu pago no Pix
        Ah, manda três em vez de duas, viu?
        Vou devolver só dois garrafões vazios, o outro
        fico devendo
        """;

    private sealed class IaFalsa : IServicoInteligenciaArtificial
    {
        public int Chamadas { get; private set; }
        public Task<string> GerarRespostaAsync(string instrucao, string mensagem,
            CancellationToken cancellationToken = default, bool retornarJson = false)
        {
            Chamadas++;
            Assert.DoesNotContain("Rua das Flores", mensagem);
            Assert.DoesNotContain("Luiza", mensagem);
            Assert.DoesNotContain("90000", mensagem);
            Assert.DoesNotContain("garrafões vazios", mensagem);
            return Task.FromResult(JsonSerializer.Serialize(new InterpretacaoPedidoDto
            {
                Intencao = "registrar_venda",
                Itens = new() { new() { Produto = "Demoágua", Quantidade = 3, TipoVenda = "troca" } },
                ModalidadeRecebimento = "entrega",
                FormaPagamento = "pix",
                SituacaoPagamento = "prometido",
                PrevisaoPagamento = "amanhã"
            }));
        }
    }

    [Fact]
    public async Task FotoSemIdentificacaoNaoEscolheClienteNemAutorizaVenda()
    {
        await using var banco = Banco();
        var (pedido, ia) = await Interpretar();
        var consulta = new ConsultaClienteAssistenteServico(banco);
        var busca = await consulta.BuscarAsync(pedido);
        Assert.Equal("sem_identificacao", busca.Situacao);
        var confirmacao = await consulta.ConfirmarAsync(busca, 1, incluirEndereco: true);
        Assert.Null(confirmacao.Cliente);
        var (r, montagem) = await Montar(banco, pedido, null);
        var resultado = await new PreparacaoRegistroVendaAssistenteServico(montagem)
            .PrepararAsync(r, Guid.NewGuid());
        Assert.Null(resultado.Dto);
        Assert.Null(r.Cliente);
        Assert.Equal(1, ia.Chamadas);
        await ConferirSemEscrita(banco);
    }

    [Fact]
    public async Task ClienteManualEPrecoConsultadoNaoConfirmamORecebimento()
    {
        await using var banco = Banco();
        var (pedido, ia) = await Interpretar();
        var (r, montagem) = await Montar(banco, pedido, await Confirmar(banco));
        var revisao = await montagem.RevisarAsync(r);

        Assert.Equal(18m, revisao.Total);
        Assert.Equal(3, Assert.Single(r.Itens).Quantidade);
        Assert.Null(r.Itens[0].PrecoConfirmado);
        Assert.True(r.Entrega == true);
        Assert.False(r.RecebimentoConfirmado);
        Assert.Null(r.Endereco);
        Assert.Null(r.Pagamento);
        Assert.Null(r.Vencimento);
        Assert.Null(r.VaziosDevolvidos);
        Assert.Null(r.ValorRecebidoConfirmado);
        Assert.False(revisao.RevisaoCompleta);
        Assert.Equal(1, ia.Chamadas);
        await ConferirSemEscrita(banco);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(2, 1)]
    [InlineData(3, 0)]
    public async Task UsaVaziosRealmenteConfirmadosEPagamentoPendente(
        int vazios, int emprestimoEsperado)
    {
        await using var banco = Banco();
        var (pedido, ia) = await Interpretar();
        var (r, montagem) = await Montar(banco, pedido, await Confirmar(banco));
        ConfirmarDados(r, vazios);
        var revisao = await montagem.RevisarAsync(r);
        Assert.True(revisao.RevisaoCompleta, string.Join(" | ", revisao.Pendencias));
        Assert.Equal(emprestimoEsperado, revisao.EmprestimosEstimados.GetValueOrDefault(1));

        var id = Guid.NewGuid();
        var resultado = await new PreparacaoRegistroVendaAssistenteServico(montagem)
            .PrepararAsync(r, id);
        var dto = Assert.IsType<CriarVendaDto>(resultado.Dto);
        Assert.Null(resultado.Erro);
        Assert.Equal(id, dto.IdSincronizacao);
        Assert.Equal(1, dto.ClienteId);
        Assert.True(dto.Entrega);
        Assert.Equal(vazios, dto.VaziosDevolvidos);
        Assert.Equal(3, Assert.Single(dto.Itens).Quantidade);
        Assert.Equal(6m, dto.Itens[0].PrecoUnitarioEsperado);
        Assert.Null(dto.FormaPagamento);
        Assert.Equal(TipoPendencia.PixPendente, dto.TipoPendencia);
        Assert.Equal(r.Vencimento, dto.DataVencimento);
        Assert.Equal(1, ia.Chamadas);
        await ConferirSemEscrita(banco);
    }

    [Fact]
    public async Task EnderecoDiferenteDoCadastroImpedePreparacaoMesmoComDemaisDadosConfirmados()
    {
        await using var banco = Banco();
        var (pedido, _) = await Interpretar();
        var (r, montagem) = await Montar(banco, pedido, await Confirmar(banco));
        ConfirmarDados(r, 2);
        r.Endereco = "Outro endereço";
        var resultado = await new PreparacaoRegistroVendaAssistenteServico(montagem)
            .PrepararAsync(r, Guid.NewGuid());
        Assert.Null(resultado.Dto);
        Assert.Contains("endereço", resultado.Erro!, StringComparison.OrdinalIgnoreCase);
        await ConferirSemEscrita(banco);
    }

    [Fact]
    public async Task AlteracaoPrecoAposConfirmacaoImpedePreparacao()
    {
        await using var banco = Banco();
        var (pedido, _) = await Interpretar();
        var (r, montagem) = await Montar(banco, pedido, await Confirmar(banco));
        ConfirmarDados(r, 2);
        (await banco.Produtos.FindAsync(1))!.PrecoTroca = 7m;
        await banco.SaveChangesAsync();
        banco.ChangeTracker.Clear();

        var resultado = await new PreparacaoRegistroVendaAssistenteServico(montagem)
            .PrepararAsync(r, Guid.NewGuid());
        Assert.Null(resultado.Dto);
        await ConferirSemEscrita(banco);
    }

    private static async Task<(InterpretacaoPedidoDto Pedido, IaFalsa Ia)> Interpretar()
    {
        var ia = new IaFalsa();
        var protecao = new ProtecaoDadosAssistente().Proteger(Mensagem);
        var previa = new PreparacaoComercialOcrAssistente().Preparar(protecao);
        var interpretador = new InterpretacaoOcrAssistenteServico(
            new InterpretacaoPedidoServico(ia, new ValidadorPedidoServico()));
        return (await interpretador.InterpretarAsync(previa, true), ia);
    }

    private static async Task<ClienteConfirmadoDto> Confirmar(SimonAguasContexto banco)
    {
        // Representa escolha explícita do funcionário após busca manual.
        var consulta = new ConsultaClienteAssistenteServico(banco);
        var busca = await consulta.BuscarAsync("Luiza Fictícia", null);
        Assert.Equal("candidato_unico", busca.Situacao);
        return Assert.IsType<ClienteConfirmadoDto>(
            (await consulta.ConfirmarAsync(busca, 1, incluirEndereco: true)).Cliente);
    }

    private static async Task<(RascunhoVendaAssistenteDto Rascunho, MontagemRascunhoVendaServico Montagem)>
        Montar(SimonAguasContexto banco, InterpretacaoPedidoDto pedido, ClienteConfirmadoDto? cliente)
    {
        var vendas = new VendaServico(banco);
        var previa = await new PreparacaoItensAssistenteServico(banco, vendas).PrepararAsync(pedido, cliente);
        return (MontagemRascunhoVendaServico.Criar(pedido, cliente, previa),
            new MontagemRascunhoVendaServico(banco, vendas));
    }

    private static void ConfirmarDados(RascunhoVendaAssistenteDto r, int vazios)
    {
        r.Entrega = true;
        r.RecebimentoConfirmado = true;
        r.Endereco = Endereco;
        r.Pagamento = PagamentoRascunho.PixPendente;
        r.Vencimento = new DateOnly(2027, 1, 5);
        r.VaziosDevolvidos = vazios;
        r.Itens[0] = r.Itens[0] with { PrecoConfirmado = 6m };
    }

    private static SimonAguasContexto Banco()
    {
        var opcoes = new DbContextOptionsBuilder<SimonAguasContexto>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var banco = new SimonAguasContexto(opcoes);
        banco.Database.EnsureCreated();
        banco.Clientes.Add(new Cliente
        {
            Id = 1, Nome = "Luiza Fictícia", Telefone = "88900000002", Endereco = Endereco,
            IdSincronizacao = Guid.NewGuid()
        });
        banco.Produtos.Add(new Produto
        {
            Id = 1, Nome = "Demoágua", PrecoTroca = 6m, PrecoCompleto = 26m,
            AdicionalTransferencia = 1m, IdSincronizacao = Guid.NewGuid()
        });
        banco.SaveChanges();
        banco.ChangeTracker.Clear();
        return banco;
    }

    private static async Task ConferirSemEscrita(SimonAguasContexto banco)
    {
        Assert.Empty(await banco.Vendas.ToListAsync());
        Assert.Empty(await banco.Pagamentos.ToListAsync());
        Assert.Empty(await banco.ContasReceber.ToListAsync());
        Assert.Empty(await banco.EmprestimosGarrafao.ToListAsync());
        Assert.Empty(await banco.MovimentacoesEstoque.ToListAsync());
        Assert.Single(await banco.Clientes.ToListAsync());
    }
}
