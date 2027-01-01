using System.Text.Json;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class MemoriaPedidoAssistenteTestes
{
    private sealed class IA : IServicoInteligenciaArtificial
    {
        public List<(string Instrucao, string Mensagem, bool Json)> Chamadas { get; } = new();
        public Queue<InterpretacaoPedidoDto> Respostas { get; } = new();
        public bool Falhar { get; set; }
        public Task<string> GerarRespostaAsync(string instrucao, string mensagem,
            CancellationToken cancellationToken = default, bool retornarJson = false)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Chamadas.Add((instrucao, mensagem, retornarJson));
            return Falhar
                ? Task.FromException<string>(new InvalidOperationException("Falha simulada"))
                : Task.FromResult(JsonSerializer.Serialize(Respostas.Dequeue()));
        }
    }

    private sealed class Relogio : TimeProvider
    {
        private DateTimeOffset _agora = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _agora;
        public void Avancar(int minutos) => _agora = _agora.AddMinutes(minutos);
    }

    private static InterpretacaoPedidoServico Servico(IA ia) => new(ia, new ValidadorPedidoServico());

    private static InterpretacaoPedidoDto Pedido(string? nome = "Luiza Fictícia",
        int quantidade = 2, string? telefone = null) => new()
    {
        Intencao = "registrar_venda", Cliente = nome, Telefone = telefone,
        Itens = new() { new() { Produto = "Demoágua", Quantidade = quantidade, TipoVenda = "troca" } },
        ModalidadeRecebimento = "retirada", FormaPagamento = "pix", SituacaoPagamento = "prometido"
    };

    [Fact]
    public async Task MensagemUnicaContinuaSemHistorico()
    {
        var ia = new IA();
        ia.Respostas.Enqueue(Pedido());
        var servico = Servico(ia);
        var mensagem = "Luiza Fictícia quer duas águas";
        var inicial = await servico.InterpretarAsync(mensagem);
        using var memoria = new MemoriaPedidoAssistente(servico, mensagem, inicial);
        Assert.Equal(mensagem, Assert.Single(ia.Chamadas).Mensagem);
        Assert.True(ia.Chamadas[0].Json);
        Assert.DoesNotContain("CONTEXTO TEMPORÁRIO", ia.Chamadas[0].Instrucao);
        Assert.NotNull(memoria.Concluir());
        Assert.Single(ia.Chamadas);
    }

    [Fact]
    public async Task ComplementosOrdenadosECorrecaoSubstituiQuantidade()
    {
        var ia = new IA();
        var inicial = Pedido();
        ia.Respostas.Enqueue(Pedido());
        ia.Respostas.Enqueue(Pedido(quantidade: 3));
        using var memoria = new MemoriaPedidoAssistente(Servico(ia), "duas águas", inicial);
        Assert.Null(await memoria.ComplementarAsync("Demoágua de troca"));
        Assert.Null(await memoria.ComplementarAsync("aliás só três"));
        Assert.Equal(new[] { "duas águas", "Demoágua de troca" },
            JsonSerializer.Deserialize<string[]>(ia.Chamadas[0].Mensagem));
        Assert.Equal(new[] { "duas águas", "Demoágua de troca", "aliás só três" },
            JsonSerializer.Deserialize<string[]>(ia.Chamadas[1].Mensagem));
        Assert.All(ia.Chamadas, c =>
        {
            Assert.True(c.Json);
            Assert.Contains("CONTEXTO TEMPORÁRIO", c.Instrucao);
        });
        Assert.Equal(3, memoria.QuantidadeMensagens);
        var final = Assert.IsType<InterpretacaoPedidoDto>(memoria.Concluir());
        Assert.Equal(3, Assert.Single(final.Itens).Quantidade);
        Assert.Equal("Luiza Fictícia", final.Cliente);
        Assert.Equal("prometido", final.SituacaoPagamento);
        Assert.True(memoria.Encerrada);
        Assert.Equal(0, memoria.QuantidadeMensagens);
        Assert.Null(memoria.Atual);
    }

    [Fact]
    public async Task ClienteDesconhecidoPodeSerIdentificadoDepois()
    {
        var ia = new IA();
        ia.Respostas.Enqueue(Pedido());
        using var memoria = new MemoriaPedidoAssistente(Servico(ia), "duas águas", Pedido(nome: null));
        Assert.Null(await memoria.ComplementarAsync("Aqui é Luiza Fictícia"));
        Assert.Equal("Luiza Fictícia", memoria.Concluir()?.Cliente);
    }

    [Theory]
    [InlineData("Maria Teste", "88900000002")]
    [InlineData(null, "88900000002")]
    [InlineData("Luiza Fictícia", "88900000003")]
    [InlineData("Luiza Fictícia", null)]
    public async Task IdentificacaoAlteradaOuPerdidaDescarta(string? nome, string? telefone)
    {
        var ia = new IA();
        ia.Respostas.Enqueue(Pedido(nome, telefone: telefone));
        using var memoria = new MemoriaPedidoAssistente(Servico(ia), "pedido da Luiza", Pedido(telefone: "88900000002"));
        Assert.NotNull(await memoria.ComplementarAsync("corrige o cliente"));
        Assert.True(memoria.Encerrada);
        Assert.Null(memoria.Concluir());
        Assert.Equal(0, memoria.QuantidadeMensagens);
    }

    [Fact]
    public async Task FormatacaoEquivalenteNaoTrocaIdentidade()
    {
        var ia = new IA();
        ia.Respostas.Enqueue(Pedido(" LUIZA  FICTICIA ", telefone: "+55 (88) 90000-0002"));
        using var memoria = new MemoriaPedidoAssistente(Servico(ia), "pedido da Luiza", Pedido(telefone: "88900000002"));
        Assert.Null(await memoria.ComplementarAsync("retirada"));
        Assert.NotNull(memoria.Concluir());
    }

    [Theory]
    [InlineData("cancelar_pedido")]
    [InlineData("alterar_pedido")]
    [InlineData("consultar_dividas")]
    [InlineData("informar_pagamento")]
    [InlineData("devolver_garrafao")]
    public async Task OutraOperacaoNaoReaproveitaRascunho(string intencao)
    {
        var ia = new IA();
        ia.Respostas.Enqueue(new() { Intencao = intencao });
        using var memoria = new MemoriaPedidoAssistente(Servico(ia), "duas águas", Pedido());
        Assert.NotNull(await memoria.ComplementarAsync("outra operação"));
        Assert.Null(memoria.Concluir());
        Assert.True(memoria.Encerrada);
    }

    [Fact]
    public async Task NaoConcluiEnquantoHouverAmbiguidade()
    {
        var ia = new IA();
        ia.Respostas.Enqueue(Pedido());
        var inicial = Pedido();
        inicial.PossuiAmbiguidade = true;
        using var memoria = new MemoriaPedidoAssistente(Servico(ia), "duas ou três águas", inicial);
        Assert.Null(memoria.Concluir());
        Assert.False(memoria.Encerrada);
        Assert.Null(await memoria.ComplementarAsync("duas"));
        Assert.NotNull(memoria.Concluir());
    }

    [Fact]
    public async Task NonaMensagemDescartaSemConsultarIA()
    {
        var ia = new IA();
        using var memoria = new MemoriaPedidoAssistente(Servico(ia), "duas águas", Pedido());
        for (int i = 1; i < MemoriaPedidoAssistente.MaximoMensagens; i++)
        {
            ia.Respostas.Enqueue(Pedido());
            Assert.Null(await memoria.ComplementarAsync("correção"));
        }
        Assert.NotNull(await memoria.ComplementarAsync("mais uma correção"));
        Assert.Equal(7, ia.Chamadas.Count);
        Assert.True(memoria.Encerrada);
    }

    [Fact]
    public async Task ExcessoDeCaracteresDescartaSemConsultarIA()
    {
        var ia = new IA();
        using var memoria = new MemoriaPedidoAssistente(Servico(ia),
            new string('a', MemoriaPedidoAssistente.MaximoCaracteres), Pedido());
        Assert.NotNull(await memoria.ComplementarAsync("b"));
        Assert.Empty(ia.Chamadas);
        Assert.True(memoria.Encerrada);
    }

    [Fact]
    public void EntradaInvalidaNaoEnviadaAoGemini()
    {
        var ia = new IA();
        var servico = Servico(ia);
        Assert.Throws<ArgumentException>(() => { _ = servico.InterpretarConversaAsync(new[] { "uma" }); });
        Assert.Throws<ArgumentException>(() => { _ = servico.InterpretarConversaAsync(Enumerable.Repeat("a", 9).ToArray()); });
        Assert.Throws<ArgumentException>(() => { _ = servico.InterpretarConversaAsync(new[] { "a", new string('b', 4000) }); });
        Assert.Throws<ArgumentException>(() => { _ = servico.InterpretarConversaAsync(new[] { "a", " " }); });
        Assert.Empty(ia.Chamadas);
    }

    [Fact]
    public async Task FalhaDaIAInvalidaVersaoAnterior()
    {
        var ia = new IA { Falhar = true };
        using var memoria = new MemoriaPedidoAssistente(Servico(ia), "duas águas", Pedido());
        await Assert.ThrowsAsync<InvalidOperationException>(() => memoria.ComplementarAsync("corrige para 3"));
        Assert.Null(memoria.Concluir());
        Assert.True(memoria.Encerrada);
    }

    [Fact]
    public async Task CancelamentoDaInterpretacaoDescarta()
    {
        var ia = new IA();
        using var memoria = new MemoriaPedidoAssistente(Servico(ia), "duas águas", Pedido());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            memoria.ComplementarAsync("três", new CancellationToken(true)));
        Assert.Null(memoria.Concluir());
        Assert.Empty(ia.Chamadas);
    }

    [Fact]
    public async Task ExpiraAposQuinzeMinutosSemAtividade()
    {
        var ia = new IA();
        var relogio = new Relogio();
        using var memoria = new MemoriaPedidoAssistente(Servico(ia), "duas águas", Pedido(), relogio);
        relogio.Avancar(15);
        Assert.Null(memoria.Atual);
        Assert.NotNull(await memoria.ComplementarAsync("retirada"));
        Assert.Empty(ia.Chamadas);
        Assert.True(memoria.Encerrada);
    }

    [Fact]
    public async Task ExpiraAposTrintaMinutosMesmoComAtividade()
    {
        var ia = new IA();
        var relogio = new Relogio();
        using var memoria = new MemoriaPedidoAssistente(Servico(ia), "duas águas", Pedido(), relogio);
        for (int i = 0; i < 2; i++)
        {
            relogio.Avancar(14);
            ia.Respostas.Enqueue(Pedido());
            Assert.Null(await memoria.ComplementarAsync("retirada"));
        }
        relogio.Avancar(2);
        Assert.True(memoria.Expirada);
        Assert.Null(memoria.Concluir());
        Assert.True(memoria.Encerrada);
        Assert.Equal(2, ia.Chamadas.Count);
    }

    [Fact]
    public async Task DescartarImpedeReutilizacao()
    {
        var ia = new IA();
        using var memoria = new MemoriaPedidoAssistente(Servico(ia), "duas águas", Pedido());
        memoria.Dispose();
        Assert.Null(memoria.Atual);
        Assert.NotNull(await memoria.ComplementarAsync("outra venda"));
        Assert.Null(memoria.Concluir());
        Assert.Empty(ia.Chamadas);
    }
}
