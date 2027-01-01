using System.Text.Json;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class ConversaContextualAssistenteTestes
{
    private sealed class IaFalsa(string resposta) : IServicoInteligenciaArtificial
    {
        public int Chamadas { get; private set; }
        public string? Mensagem { get; private set; }
        public string? Instrucao { get; private set; }
        public Task<string> GerarRespostaAsync(string instrucao, string mensagem,
            CancellationToken cancellationToken = default, bool retornarJson = false)
        {
            Assert.True(retornarJson);
            Assert.Contains("Não tem acesso ao banco", instrucao);
            Chamadas++;
            Mensagem = mensagem;
            Instrucao = instrucao;
            return Task.FromResult(resposta);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AdministracaoCombinadaRestauraApenasMarcadoresLocais(bool imagem)
    {
        var previa = ConversaContextualAssistenteServico.Preparar(
            "Cadastre cliente chamada Lara Fictícia, telefone 88900000009; reajuste todas as trocas em 10%.",
            [], imagem);
        Assert.DoesNotContain("Lara Fictícia", previa.TextoParaEnviar);
        Assert.DoesNotContain("88900000009", previa.TextoParaEnviar);
        var nome = previa.DadosLocais.Single(d => d.Tipo == "CLIENTE");
        var telefone = previa.DadosLocais.Single(d => d.Tipo == "TELEFONE");
        var fake = new IaFalsa(JsonSerializer.Serialize(new { tipo = "administracao",
            administracao = new object[] {
                new { acao = "cadastrar_cliente", cliente = nome.Identificador, telefone = telefone.Identificador, endereco = "Endereço inventado" },
                new { acao = "reajustar_preco", escopo = "todos", modalidade = "troca", modo = "percentual", valor = 10 }
            }}));
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        Assert.Equal("administracao", r.Tipo);
        Assert.Equal(2, r.Administracao!.Count);
        Assert.Equal("Lara Fictícia", r.Administracao[0].Cliente);
        Assert.Equal("88900000009", r.Administracao[0].Telefone);
        Assert.Null(r.Administracao[0].Endereco);
        Assert.Equal("todos", r.Administracao[1].Escopo);
        Assert.Equal(10m, r.Administracao[1].Valor);
        Assert.Null(r.Pedido);
    }

    [Theory]
    [InlineData(false, "Gostaria de adicionar uma nova compradora chamada Larissa Teste 2027, que mora na Rua das Flores, número 85.")]
    [InlineData(true, "Cadastrar cliente\nNome: Larissa Teste 2027\nEndereço: Rua das Flores, 85")]
    public async Task CadastroRecuperaNomeDeclaradoAtualQuandoIaOmite(bool imagem, string texto)
    {
        var previa = ConversaContextualAssistenteServico.Preparar(texto, [], imagem, ["Larissa Teste"]);
        var endereco = previa.DadosLocais.Single(d => d.Tipo == "ENDERECO");
        var fake = new IaFalsa(JsonSerializer.Serialize(new { tipo = "administracao",
            administracao = new[] { new { acao = "cadastrar_cliente", cliente = (string?)null, endereco = endereco.Identificador } } }));
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        Assert.Equal("administracao", r.Tipo);
        Assert.Equal("Larissa Teste 2027", r.Administracao!.Single().Cliente);
        Assert.Contains("Rua das Flores", r.Administracao!.Single().Endereco);
        Assert.DoesNotContain("Larissa", fake.Mensagem!);
        Assert.DoesNotContain("Rua das Flores", fake.Mensagem!);
    }

    [Theory]
    [InlineData(null, "perto da praça")]
    [InlineData("[REFERENCIA_99]", null)]
    [InlineData("Referência inventada", null)]
    public async Task CadastroOcrApresentacaoEReferenciaExplicitamenteRotulada(string? referenciaIa, string? esperada)
    {
        var previa = ConversaContextualAssistenteServico.Preparar(
            "Camila Teste 2027\nBom dia! Pode me cadastrar como nova cliente?\nMeu nome é Camila Teste 2027.\nEndereço: Rua das Acácias, 120.\nPonto de referência: perto da praça.",
            [], true);
        var endereco = previa.DadosLocais.Single(d => d.Tipo == "ENDERECO");
        var fake = new IaFalsa(JsonSerializer.Serialize(new { tipo = "administracao",
            administracao = new[] { new { acao = "cadastrar_cliente", cliente = (string?)null,
                endereco = endereco.Identificador, pontoReferencia = referenciaIa } } }));
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        var cadastro = Assert.Single(r.Administracao!);
        Assert.Equal("Camila Teste 2027", cadastro.Cliente);
        Assert.Equal("Rua das Acácias, 120", cadastro.Endereco);
        Assert.Equal(esperada, cadastro.PontoReferencia);
        Assert.DoesNotContain("Camila", fake.Mensagem!);
        Assert.DoesNotContain("Rua das Acácias", fake.Mensagem!);
        Assert.DoesNotContain("perto da praça", fake.Mensagem!);
    }

    [Fact]
    public async Task CadastroOcrNaoEscolheEntreReferenciasDistintas()
    {
        var previa = ConversaContextualAssistenteServico.Preparar(
            "Meu nome é Camila Teste 2027.\nReferência: perto da praça.\nReferência: ao lado da escola.", [], true);
        var fake = new IaFalsa("""{"tipo":"administracao","administracao":[{"acao":"cadastrar_cliente"}]}""");
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        Assert.Equal("Camila Teste 2027", r.Administracao!.Single().Cliente);
        Assert.Null(r.Administracao!.Single().PontoReferencia);
    }

    [Theory]
    [InlineData(false, "Cadastre cliente.", null)]
    [InlineData(false, "Cadastre cliente chamada Ana Teste e cliente chamada Bia Teste.", null)]
    [InlineData(false, "Cadastre cliente chamada Ana Teste.", "[CLIENTE_99]")]
    [InlineData(false, "Cadastre cliente chamada Ana Teste.", "Nome inventado")]
    [InlineData(true, "Cadastre cliente.", null)]
    public async Task CadastroNaoAdivinhaNomeAmbiguoHistoricoOuInvalido(bool imagem, string texto, string? informado)
    {
        var previa = ConversaContextualAssistenteServico.Preparar(texto,
            imagem ? [] : ["Conheço uma cliente chamada Carla Teste."], imagem);
        var fake = new IaFalsa(JsonSerializer.Serialize(new { tipo = "administracao",
            administracao = new[] { new { acao = "cadastrar_cliente", cliente = informado } } }));
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        Assert.Equal("administracao", r.Tipo);
        Assert.Null(r.Administracao!.Single().Cliente);
    }

    [Theory]
    [InlineData("""{"tipo":"administracao","administracao":[{"acao":"cadastrar_cliente","confirmado":true}]}""")]
    [InlineData("""{"tipo":"administracao","administracao":[{"acao":"editar_cliente","Acao":"cadastrar_cliente"}]}""")]
    public async Task AdministracaoRejeitaCamposDeConfirmacaoOuDuplicados(string json)
    {
        await Assert.ThrowsAnyAsync<Exception>(() =>
            new ConversaContextualAssistenteServico(new IaFalsa(json)).InterpretarAsync(new("Mensagem atual:\nTeste", [])));
    }

    [Fact]
    public async Task AdministracaoNaoMisturaVendaComReajuste()
    {
        var fake = new IaFalsa("""{"tipo":"administracao","administracao":[{"acao":"reajustar_preco"}],"pedido":{"intencao":"registrar_venda"}}""");
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(new("Mensagem atual:\nTeste", []));
        Assert.Equal("esclarecer", r.Tipo);
        Assert.Null(r.Administracao);
    }

    [Theory]
    [InlineData("[CLIENTE_01]", "João Teste")]
    [InlineData("Nome inventado", null)]
    [InlineData(null, "João Teste")]
    public async Task EntregaContextualSomenteSugestaoComClienteProtegido(string? informado, string? esperado)
    {
        var previa = new PreviaContextualAssistente("Mensagem atual:\nEntreguei para [CLIENTE_01].",
            [new("[CLIENTE_01]", "CLIENTE", "João Teste")]);
        var json = JsonSerializer.Serialize(new { tipo = "entrega", resposta = "Confira.",
            entrega = new { cliente = informado, formaPagamento = "pix", valorPagamentoInformado = 12m } });
        var resultado = await new ConversaContextualAssistenteServico(new IaFalsa(json)).InterpretarAsync(previa);
        Assert.Equal("entrega", resultado.Tipo);
        Assert.Equal(esperado, resultado.Entrega!.Cliente);
        Assert.Equal("pix", resultado.Entrega.FormaPagamento);
        Assert.Equal(12m, resultado.Entrega.ValorPagamentoInformado);
        Assert.Null(resultado.Pedido);
    }

    [Fact]
    public async Task EntregaContextualNaoAceitaOcrOuOperacaoMista()
    {
        var fake = new IaFalsa("""{"tipo":"entrega","resposta":"Confira.","entrega":{"cliente":null}}""");
        var resultado = await new ConversaContextualAssistenteServico(fake)
            .InterpretarAsync(new("Texto extraído da imagem:\nEntreguei.", []));
        Assert.Equal("esclarecer", resultado.Tipo);
        Assert.Null(resultado.Entrega);
        foreach (var json in new[]
        {
            """{"tipo":"entrega","entrega":{"cliente":null},"despesa":{"valor":12}}""",
            """{"tipo":"entrega","entrega":{"cliente":null},"compra":{"quantidade":2}}""",
            """{"tipo":"entrega","entrega":{"cliente":null},"consulta":{"assunto":"entregas"}}"""
        })
        {
            fake = new IaFalsa(json);
            resultado = await new ConversaContextualAssistenteServico(fake)
                .InterpretarAsync(new("Mensagem atual:\nEntreguei.", []));
            Assert.Equal("esclarecer", resultado.Tipo);
            Assert.Null(resultado.Entrega);
        }
    }

    [Fact]
    public async Task EntregaContextualRejeitaCamposDeEscrita()
    {
        var fake = new IaFalsa("""{"tipo":"entrega","entrega":{"cliente":null,"vendaId":32,"confirmado":true}}""");
        await Assert.ThrowsAsync<JsonException>(() => new ConversaContextualAssistenteServico(fake)
            .InterpretarAsync(new("Mensagem atual:\nEntreguei.", [])));
        fake = new IaFalsa("""{"tipo":"entrega","entrega":{"cliente":null},"confirmado":true}""");
        await Assert.ThrowsAsync<InvalidDataException>(() => new ConversaContextualAssistenteServico(fake)
            .InterpretarAsync(new("Mensagem atual:\nEntreguei.", [])));
    }

    [Theory]
    [InlineData("Oi!")]
    [InlineData("Olá")]
    [InlineData("Boa tarde")]
    [InlineData("Obrigado")]
    public void SaudacoesLocais(string texto) =>
        Assert.False(string.IsNullOrWhiteSpace(ConversaContextualAssistenteServico.ResponderLocal(texto)));

    [Fact]
    public void SaudacaoComPedidoNaoEhApenasSaudacao() =>
        Assert.Null(ConversaContextualAssistenteServico.ResponderLocal("Oi, manda duas Demoágua"));

    [Fact]
    public async Task TextoContextualLivreComDadosProtegidosNaoEnviaOriginais()
    {
        var previa = ConversaContextualAssistenteServico.Preparar(
            "Meu nome é Ana Teste.\nEntrega na Rua das Flores, 85.\nMeu email é ana@example.invalid.\nQuero 2 Demoágua.",
            ["Como funciona o sistema?"], false);
        Assert.Contains("Mensagem anterior", previa.TextoParaEnviar);
        Assert.DoesNotContain("Ana Teste", previa.TextoParaEnviar);
        Assert.DoesNotContain("Rua das Flores", previa.TextoParaEnviar);
        Assert.DoesNotContain("ana@example.invalid", previa.TextoParaEnviar);
        var fake = new IaFalsa("""{"tipo":"conversa","resposta":"Posso ajudar com vendas.","pedido":null}""");
        Assert.Equal(0, fake.Chamadas);
        var resultado = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        Assert.Equal(previa.TextoParaEnviar, fake.Mensagem);
        Assert.Equal(1, fake.Chamadas);
        Assert.Equal("conversa", resultado.Tipo);
        Assert.Null(resultado.Pedido);
    }

    [Fact]
    public async Task ManualFixoAcompanhaInstrucaoSemAlterarTextoAutorizado()
    {
        var previa = ConversaContextualAssistenteServico.Preparar(
            "Como registro uma compra?", [], false);
        var fake = new IaFalsa("""
            {"tipo":"conversa","resposta":"Abra Mais e Estoque e compras.","pedido":null}
            """);

        var resultado = await new ConversaContextualAssistenteServico(fake)
            .InterpretarAsync(previa);

        Assert.Equal(previa.TextoParaEnviar, fake.Mensagem);
        Assert.DoesNotContain("BASE DE CONHECIMENTO", fake.Mensagem!);
        Assert.Contains("BASE DE CONHECIMENTO SIMON ÁGUAS", fake.Instrucao!);
        Assert.Contains("Nova compra", fake.Instrucao!);
        Assert.Contains("A compra gera uma despesa automaticamente", fake.Instrucao!);
        Assert.Contains("Quite o fiado anterior", fake.Instrucao!);
        Assert.Contains("Gerar PDF", fake.Instrucao!);
        Assert.Contains("não registra venda", fake.Instrucao!);
        Assert.Equal(1, fake.Chamadas);
        Assert.Equal("conversa", resultado.Tipo);
        Assert.Null(resultado.Pedido);
    }

    [Fact]
    public async Task AceitaCabecalhoHorarioERuidoParaInterpretacaoContextual()
    {
        var previa = ConversaContextualAssistenteServico.Preparar(
            "Cliente fictício\nConversa de teste\nQuero 2 Demoágua de troca.\n15:26\nQuero retirada.\n15:27", [], true);
        var fake = new IaFalsa("""{"tipo":"pedido","resposta":"pedido","pedido":{"intencao":"registrar_venda","itens":[{"produto":"Demoágua","quantidade":2,"tipoVenda":"troca"}],"modalidadeRecebimento":"retirada"}}""");
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        Assert.Equal("pedido", r.Tipo);
        Assert.Equal("retirada", r.Pedido!.ModalidadeRecebimento);
        Assert.Equal(2, r.Pedido.Itens.Single().Quantidade);
    }

    [Fact]
    public async Task RestauraSomenteIdentificadoresExistentesEValidaVenda()
    {
        var previa = ConversaContextualAssistenteServico.Preparar(
            "Meu nome é Ana Teste.\nEntrega na Rua das Flores, 85.\nQuero 3 Demoágua de troca.\nVou devolver dois vazios.", [], false);
        var cliente = previa.DadosLocais.Single(d => d.Tipo == "CLIENTE").Identificador;
        var endereco = previa.DadosLocais.Single(d => d.Tipo == "ENDERECO").Identificador;
        var fake = new IaFalsa(JsonSerializer.Serialize(new RespostaContextualAssistente
        {
            Tipo = "pedido",
            Pedido = new()
            {
                Intencao = "registrar_venda", Cliente = cliente, Endereco = endereco,
                Telefone = "Telefone inventado", ModalidadeRecebimento = "entrega",
                Itens = [new() { Produto = "Demoágua", Quantidade = 3, TipoVenda = "troca", PrecoReferenciado = 0.01m }],
                FormaPagamento = "pix", SituacaoPagamento = "confirmado", Observacoes = "Pagamento recebido."
            },
            VaziosDeclarados = 2
        }));
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        Assert.Equal("pedido", r.Tipo);
        Assert.Equal("Ana Teste", r.Pedido!.Cliente);
        Assert.Equal("Rua das Flores, 85", r.Pedido.Endereco);
        Assert.Null(r.Pedido.Telefone);
        Assert.Null(r.Pedido.Itens.Single().PrecoReferenciado);
        Assert.Equal("nao_informado", r.Pedido.SituacaoPagamento);
        Assert.Equal(2, r.VaziosDeclarados);
        Assert.Equal(1, r.EmprestimoPrevisto);
        Assert.Contains("Confirmar recebimento físico", r.Pedido.Observacoes);
    }

    [Theory]
    [InlineData("informar_pagamento", false, 2)]
    [InlineData("registrar_venda", true, 2)]
    [InlineData("registrar_venda", false, 101)]
    [InlineData("registrar_venda", false, -1)]
    public async Task NaoAbreVendaComOperacaoAmbiguaOuInvalida(string intencao, bool ambiguidade, int quantidade)
    {
        var previa = ConversaContextualAssistenteServico.Preparar("Texto de teste", [], false);
        var fake = new IaFalsa(JsonSerializer.Serialize(new RespostaContextualAssistente
        {
            Tipo = "pedido",
            Pedido = new()
            {
                Intencao = intencao, PossuiAmbiguidade = ambiguidade,
                Itens = [new() { Produto = "Demoágua", Quantidade = quantidade }]
            }
        }));
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        Assert.Equal("esclarecer", r.Tipo);
        Assert.Null(r.Pedido);
    }

    [Fact]
    public async Task ConversaNuncaAbreRascunhoMesmoSeModeloDevolverPedido()
    {
        var previa = ConversaContextualAssistenteServico.Preparar("Como vendo fiado?", [], false);
        var r = await new ConversaContextualAssistenteServico(new IaFalsa(
            """{"tipo":"conversa","resposta":"Use a tela Nova venda.","pedido":{"intencao":"registrar_venda","itens":[{"produto":"Demoágua","quantidade":5}]}}""")).InterpretarAsync(previa);
        Assert.Null(r.Pedido);
        Assert.Equal("conversa", r.Tipo);
    }

    [Fact]
    public void HistoricoComLimitesEImagemSemMistura()
    {
        Assert.Throws<InvalidDataException>(() => ConversaContextualAssistenteServico.Preparar("oi", ["outra mensagem"], true));
        Assert.Throws<InvalidDataException>(() => ConversaContextualAssistenteServico.Preparar("oi", ["a","b","c","d","e"], false));
        Assert.Throws<InvalidDataException>(() => ConversaContextualAssistenteServico.Preparar("oi", [new string('x',4000),new string('y',4000)], false));
    }

    [Fact]
    public void PrintLongoTemLimiteProprioSemAmpliarMensagensComuns()
    {
        var texto = "Ontem\nPedido antigo entregue.\nHoje\n" + new string('x', 12000);
        var previa = ConversaContextualAssistenteServico.Preparar(texto, [], true);
        Assert.Contains("Ontem", previa.TextoParaEnviar);
        Assert.Contains("Hoje", previa.TextoParaEnviar);
        Assert.EndsWith(new string('x', 12000), previa.TextoParaEnviar);
        Assert.Throws<InvalidDataException>(() =>
            ConversaContextualAssistenteServico.Preparar(texto, [], false));
        Assert.Throws<InvalidDataException>(() =>
            ConversaContextualAssistenteServico.Preparar(new string('x', 14001), [], true));
        Assert.Throws<InvalidDataException>(() =>
            ConversaContextualAssistenteServico.Preparar(texto, ["outra conversa"], true));
    }

    [Fact]
    public async Task PrintLongoPreservaCronologiaEOrientaGeminiASepararPedidos()
    {
        var texto = "Ontem\nQuero 2 Testeágua.\nEntregue.\nHoje\n" +
            "Quero 5 Demoágua.\nMelhor 4.\nObrigado!";
        var previa = ConversaContextualAssistenteServico.Preparar(texto, [], true);
        // Provedor falso: testa o contrato, não a capacidade semântica do Gemini.
        var fake = new IaFalsa("""
            {"tipo":"pedido","resposta":"Complete o formulário.","vaziosDeclarados":null,
            "pedido":{"intencao":"registrar_venda","itens":[{"produto":"Demoágua","quantidade":4}]}}
            """);
        var resultado = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        Assert.Equal(previa.TextoParaEnviar, fake.Mensagem);
        Assert.Contains("pedido NOVO mais recente", fake.Instrucao!);
        Assert.Contains("não volte automaticamente", fake.Instrucao!);
        Assert.Contains("sobreposição de bordas", fake.Instrucao!);
        Assert.Equal("pedido", resultado.Tipo);
        Assert.Equal(4, Assert.Single(resultado.Pedido!.Itens).Quantidade);
    }

    [Fact]
    public async Task PreviaContextualTemDonoETokenDeUsoUnico()
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var previa = ConversaContextualAssistenteServico.Preparar("Como funciona o Pix pendente?", [], false);
        var id = store.CriarContextual("dono", previa)!.Value.Id;
        Assert.Null(store.Consumir("dono", id)); // rota rígida não pode usar prévia contextual
        Assert.Null(store.ConsumirContextual("outro", id));
        var resultados = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(_ => Task.Run(() => store.ConsumirContextual("dono", id))));
        Assert.Single(resultados, r => r is not null);
        Assert.Null(store.ConsumirContextual("dono", id));
    }

    [Fact]
    public void LimitesSaoCompartilhadosEDescarteRemovePrevia()
    {
        using var store = new PreviaHttpAssistenteServico(TimeProvider.System);
        var previa = ConversaContextualAssistenteServico.Preparar("Como funciona?", [], false);
        var ids = Enumerable.Range(0, 4).Select(_ => store.CriarContextual("dono", previa)!.Value.Id).ToArray();
        Assert.Null(store.CriarContextual("dono", previa));
        Assert.False(store.Descartar("outro", ids[0]));
        Assert.True(store.Descartar("dono", ids[0]));
        Assert.NotNull(store.CriarContextual("dono", previa));
    }

    [Fact]
    public async Task PedidoGenericoComQuantidadeAbreFormularioSemInventarMarca()
    {
        var previa = ConversaContextualAssistenteServico.Preparar(
            "Aqui? 1525\nBoa tarde, gostaria de 12 galão de água para entregar aqui em Aguaí na minha loja ,...",
            [], true);
        Assert.DoesNotContain("Aguaí", previa.TextoParaEnviar);
        var endereco = previa.DadosLocais.Single(d => d.Tipo == "ENDERECO");
        var fake = new IaFalsa("""
            {"tipo":"pedido","resposta":"Complete os dados.","pedido":{"intencao":"registrar_venda",
            "itens":[{"produto":null,"quantidade":"12","tipoVenda":null}],
            "modalidadeRecebimento":"entrega","endereco":"[ENDERECO_01]"}}
            """);
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        Assert.Equal("pedido", r.Tipo);
        Assert.Equal("entrega", r.Pedido!.ModalidadeRecebimento);
        Assert.Equal(endereco.ValorOriginal, r.Pedido.Endereco);
        Assert.Null(r.Pedido.Itens.Single().Produto);
        Assert.Equal(12, r.Pedido.Itens.Single().Quantidade);
        Assert.NotEmpty(r.Pedido.InformacoesFaltantes);
        Assert.Null(r.Pedido.FormaPagamento);
        Assert.Null(r.VaziosDeclarados);
        Assert.Equal(1, fake.Chamadas);
    }

    [Fact]
    public async Task ProtegeNomeNaFraseComercialSemPerderPromessaDePix()
    {
        var previa = ConversaContextualAssistenteServico.Preparar(
            "Demoágua, só a troca, cliente João Teste e vai pagar no Pix amanhã.", [], false);
        Assert.DoesNotContain("João Teste", previa.TextoParaEnviar);
        Assert.Contains("e vai pagar no Pix amanhã", previa.TextoParaEnviar);
        var cliente = Assert.Single(previa.DadosLocais, d => d.Tipo == "CLIENTE");
        Assert.Equal("João Teste", cliente.ValorOriginal);
        var fake = new IaFalsa("""
            {"tipo":"pedido","pedido":{"intencao":"registrar_venda","cliente":"[CLIENTE_01]",
            "itens":[{"produto":"Demoágua","quantidade":12,"tipoVenda":"troca"}],
            "formaPagamento":"pix","situacaoPagamento":"prometido","previsaoPagamento":"amanhã"}}
            """);
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        Assert.Equal("pedido", r.Tipo);
        Assert.Equal("João Teste", r.Pedido!.Cliente);
        Assert.Equal("prometido", r.Pedido.SituacaoPagamento);
    }

    [Theory]
    [InlineData("""{"intencao":"registrar_venda","itens":[{"produto":null,"quantidade":12}],"modalidadeRecebimento":"entrega"}""")]
    [InlineData("""{"pedido":{"intencao":"registrar_venda","itens":[{"produto":null,"quantidade":12}],"modalidadeRecebimento":"entrega"}}""")]
    [InlineData("""{"tipo":" PEDIDO ","pedido":{"intencao":"registrar_venda","itens":[{"produto":null,"quantidade":12}],"modalidadeRecebimento":"entrega"}}""")]
    public async Task AceitaFormatoDePedidoSemEnvelopeComRevisaoObrigatoria(string json)
    {
        var previa = ConversaContextualAssistenteServico.Preparar(
            "Aqui? 1525\nBoa tarde, gostaria de 12 galão de água para entregar aqui em Aguaí na minha loja ,...",
            [], true);
        var fake = new IaFalsa(json);
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(previa);
        Assert.Equal("pedido", r.Tipo);
        Assert.Equal(12, r.Pedido!.Itens.Single().Quantidade);
        Assert.Null(r.Pedido.Itens.Single().Produto);
        Assert.Equal("entrega", r.Pedido.ModalidadeRecebimento);
        Assert.Equal(1, fake.Chamadas);
        Assert.Contains("{\"tipo\":\"pedido\",\"resposta\":", fake.Instrucao);
    }

    [Theory]
    [InlineData("""{"intencao":"registrar_venda","possuiAmbiguidade":true,"itens":[{"quantidade":12}]}""")]
    [InlineData("""{"intencao":"registrar_venda","itens":[{"quantidade":101}]}""")]
    [InlineData("""{"intencao":"registrar_venda","pagamentoParcialInformado":true,"itens":[{"quantidade":2}]}""")]
    public async Task FormatoSemEnvelopeAindaRejeitaPedidoInseguro(string json)
    {
        var previa = ConversaContextualAssistenteServico.Preparar("Pedido para teste.", [], false);
        var r = await new ConversaContextualAssistenteServico(new IaFalsa(json)).InterpretarAsync(previa);
        Assert.Equal("esclarecer", r.Tipo);
        Assert.Null(r.Pedido);
    }

    [Theory]
    [InlineData("""{"intencao":"informar_pagamento","itens":[{"quantidade":2}]}""")]
    [InlineData("""{"tipo":"desconhecido","intencao":"registrar_venda","itens":[{"quantidade":2}]}""")]
    [InlineData("""{"tipo":null,"intencao":"registrar_venda","itens":[{"quantidade":2}]}""")]
    [InlineData("""{"tipo":"conversa","TIPO":"pedido","pedido":{"intencao":"registrar_venda","itens":[{"quantidade":2}]}}""")]
    [InlineData("""[{"intencao":"registrar_venda","itens":[{"quantidade":2}]}]""")]
    public async Task ClassificacaoInvalidaNaoPodeSerTransformadaEmVenda(string json)
    {
        var previa = ConversaContextualAssistenteServico.Preparar("Texto de teste.", [], false);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new ConversaContextualAssistenteServico(new IaFalsa(json)).InterpretarAsync(previa));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SugereDespesaPorTextoOuOcrSemConfirmar(bool imagem)
    {
        var fake = new IaFalsa("""{"tipo":"despesa","pedido":null,"vaziosDeclarados":null,"despesa":{"categoria":"Combustível","descricao":"Gasolina","valor":50.25,"data":"2026-12-29"}}""");
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(
            ConversaContextualAssistenteServico.Preparar("Gasolina 50,25 em 29/12/2026", [], imagem));
        Assert.Equal("despesa", r.Tipo);
        Assert.Equal(50.25m, r.Despesa!.Valor);
        Assert.Equal("Combustível", r.Despesa.Categoria);
        Assert.Equal("2026-12-29", r.Despesa.Data);
        Assert.Null(r.Pedido);
        Assert.Null(r.Consulta);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("12.345")]
    [InlineData("10000000000")]
    public async Task SugestaoInvalidaNaoPreencheValor(string valor)
    {
        var fake = new IaFalsa("{\"tipo\":\"despesa\",\"despesa\":{\"valor\":" + valor + ",\"data\":\"qualquer\",\"descricao\":\"[CLIENTE_01]\"}}");
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(
            ConversaContextualAssistenteServico.Preparar("Registre uma despesa", [], false));
        Assert.Equal("despesa", r.Tipo);
        Assert.Null(r.Despesa!.Valor);
        Assert.Null(r.Despesa.Data);
        Assert.Null(r.Despesa.Descricao);
    }

    [Theory]
    [InlineData("""{"tipo":"despesa","pedido":{"intencao":"registrar_venda"},"despesa":{"valor":50}}""")]
    [InlineData("""{"tipo":"despesa","consulta":{"assunto":"estoque"},"despesa":{"valor":50}}""")]
    [InlineData("""{"tipo":"pedido","despesa":{"valor":50}}""")]
    public async Task OperacoesContraditoriasNaoAbremFormulario(string resposta)
    {
        var r = await new ConversaContextualAssistenteServico(new IaFalsa(resposta)).InterpretarAsync(
            ConversaContextualAssistenteServico.Preparar("Teste", [], false));
        Assert.Equal("esclarecer", r.Tipo);
        Assert.Null(r.Despesa);
    }

    [Fact]
    public async Task CategoriaCompraDeAguaOrientaEntradaDeEstoque()
    {
        var fake = new IaFalsa("""{"tipo":"despesa","despesa":{"categoria":"Compra de água","valor":60}}""");
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(
            ConversaContextualAssistenteServico.Preparar("Comprei água", [], false));
        Assert.Equal("conversa", r.Tipo);
        Assert.Contains("Estoque e compras", r.Resposta);
        Assert.Null(r.Despesa);
    }

    [Theory]
    [InlineData("""{"tipo":"despesa","despesa":{"valor":50,"confirmado":true}}""")]
    [InlineData("""{"tipo":"despesa","despesa":{"valor":50,"categoriaId":1}}""")]
    public async Task SugestaoNaoAceitaIdsOuConfirmacaoDaIa(string resposta)
    {
        var tarefa = new ConversaContextualAssistenteServico(new IaFalsa(resposta)).InterpretarAsync(
            ConversaContextualAssistenteServico.Preparar("Teste", [], false));
        await Assert.ThrowsAsync<JsonException>(() => tarefa);
    }

    [Fact]
    public async Task RejeitaValoresDuplicadosNaSugestao()
    {
        var fake = new IaFalsa("""{"tipo":"despesa","despesa":{"valor":5,"Valor":50}}""");
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new ConversaContextualAssistenteServico(fake).InterpretarAsync(
                ConversaContextualAssistenteServico.Preparar("Teste", [], false)));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompraApenasSugereEntrada(bool imagem)
    {
        var fake = new IaFalsa("""{"tipo":"compra","compra":{"produto":"Testeágua","quantidade":20,"custoUnitario":3.50,"data":"2026-12-29"}}""");
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(
            ConversaContextualAssistenteServico.Preparar("Compra de 20 Testeágua a 3,50 cada", [], imagem));
        Assert.Equal("compra", r.Tipo);
        Assert.Equal(20, r.Compra!.Quantidade);
        Assert.Equal(3.50m, r.Compra.CustoUnitario);
        Assert.Equal("Testeágua", r.Compra.Produto);
        Assert.Null(r.Pedido);
        Assert.Null(r.Despesa);
    }

    [Fact]
    public async Task CompraInvalidaNaoInventaDados()
    {
        var fake = new IaFalsa("""{"tipo":"compra","compra":{"produto":"[CLIENTE_01]","quantidade":0,"custoUnitario":3.501,"data":"invalida"}}""");
        var r = await new ConversaContextualAssistenteServico(fake).InterpretarAsync(
            ConversaContextualAssistenteServico.Preparar("Compra de água", [], false));
        Assert.Equal("compra", r.Tipo);
        Assert.Null(r.Compra!.Produto);
        Assert.Null(r.Compra.Quantidade);
        Assert.Null(r.Compra.CustoUnitario);
        Assert.Null(r.Compra.Data);
    }

    [Theory]
    [InlineData("""{"tipo":"compra","compra":{"produto":"Demoágua"},"despesa":{"valor":50}}""")]
    [InlineData("""{"tipo":"despesa","compra":{"produto":"Demoágua"},"despesa":{"valor":50}}""")]
    [InlineData("""{"tipo":"compra","pedido":{"intencao":"registrar_venda"},"compra":{"produto":"Demoágua"}}""")]
    public async Task CompraMisturadaComOutraOperacaoEsclarece(string json)
    {
        var r = await new ConversaContextualAssistenteServico(new IaFalsa(json)).InterpretarAsync(
            ConversaContextualAssistenteServico.Preparar("Teste", [], false));
        Assert.Equal("esclarecer", r.Tipo);
        Assert.Null(r.Compra);
    }

    [Theory]
    [InlineData("""{"tipo":"compra","compra":{"produtoId":1}}""")]
    [InlineData("""{"tipo":"compra","compra":{"confirmado":true}}""")]
    public async Task CompraNaoAceitaIdsOuConfirmacaoDaIa(string json)
    {
        await Assert.ThrowsAsync<JsonException>(() =>
            new ConversaContextualAssistenteServico(new IaFalsa(json)).InterpretarAsync(
                ConversaContextualAssistenteServico.Preparar("Teste", [], false)));
    }
    [Fact]
    public void AjudaExplicaRegistroPeloChatESemOperacao()
    {
        var despesa = ConversaContextualAssistenteServico.ResponderLocal("Como faço para registrar uma despesa?");
        Assert.NotNull(despesa);
        Assert.Contains("chat", despesa);
        Assert.Contains("confirme", despesa);
        var compra = ConversaContextualAssistenteServico.ResponderLocal("Como registrar uma compra de água?");
        Assert.NotNull(compra);
        Assert.Contains("estoque", compra);
        Assert.Contains("despesa automaticamente", compra);
    }
}
