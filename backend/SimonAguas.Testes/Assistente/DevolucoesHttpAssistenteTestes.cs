using SimonAguas.API.Servicos.Assistente;
using SimonAguas.API.DTOs.Assistente;
using System.Text.Json;
using System.ComponentModel.DataAnnotations;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class DevolucoesHttpAssistenteTestes
{
    private sealed class Relogio : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } =
            new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Agora;
    }

    private static DadosDevolucaoHttpAssistente Dados(int emprestimoId = 10) => new(
        2, "João Teste", emprestimoId, Guid.NewGuid(), 1, "Demoágua", 2, 1);

    [Fact]
    public void CriaRevisaoComChaveNovaEValidade()
    {
        var relogio = new Relogio();
        using var store = new DevolucoesHttpAssistenteServico(relogio);
        var dados = Dados();
        var revisao = Assert.IsType<RevisaoDevolucaoHttpAssistente>(
            store.Criar("usuario", dados));

        Assert.NotEqual(Guid.Empty, revisao.Id);
        Assert.Equal(1L, revisao.Versao);
        Assert.Equal(relogio.Agora.Add(DevolucoesHttpAssistenteServico.Validade),
            revisao.ExpiraEm);
        Assert.Equal(dados, revisao.Dados);
        Assert.Equal(revisao, store.Obter("usuario", revisao.Id));
    }

    [Fact]
    public void OutroUsuarioNaoPodeObterConsumirOuDescartar()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var revisao = store.Criar("dono", Dados())!;

        Assert.Null(store.Obter("outro", revisao.Id));
        Assert.Equal(ResultadoConsumoDevolucao.Ausente,
            store.Consumir("outro", revisao.Id, revisao.Versao, out var alheia));
        Assert.Null(alheia);
        Assert.Equal(ResultadoConsumoDevolucao.Ausente,
            store.Descartar("outro", revisao.Id, revisao.Versao));
        Assert.Equal(revisao, store.Obter("dono", revisao.Id));
    }

    [Fact]
    public void VersaoIncorretaNaoConsomeRevisao()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var revisao = store.Criar("dono", Dados())!;

        Assert.Equal(ResultadoConsumoDevolucao.Conflito,
            store.Consumir("dono", revisao.Id, revisao.Versao + 1, out var invalida));
        Assert.Null(invalida);
        Assert.Equal(ResultadoConsumoDevolucao.Conflito,
            store.Descartar("dono", revisao.Id, 0));
        Assert.Equal(revisao, store.Obter("dono", revisao.Id));
    }

    [Fact]
    public void ConsomeUmaUnicaVez()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var revisao = store.Criar("dono", Dados())!;

        Assert.Equal(ResultadoConsumoDevolucao.Ok,
            store.Consumir("dono", revisao.Id, revisao.Versao, out var obtida));
        Assert.Equal(revisao, obtida);
        Assert.Equal(ResultadoConsumoDevolucao.Ausente,
            store.Consumir("dono", revisao.Id, revisao.Versao, out var repetida));
        Assert.Null(repetida);
    }

    [Fact]
    public async Task ConsumoConcorrenteTemExatamenteUmVencedor()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var revisao = store.Criar("dono", Dados())!;

        var resultados = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(indice => Task.Run(() =>
                store.Consumir("dono", revisao.Id, revisao.Versao, out _))));

        Assert.Single(resultados, r => r == ResultadoConsumoDevolucao.Ok);
        Assert.Equal(19, resultados.Count(r => r == ResultadoConsumoDevolucao.Ausente));
    }

    [Fact]
    public void RevisaoExpiradaNaoPodeSerUsada()
    {
        var relogio = new Relogio();
        using var store = new DevolucoesHttpAssistenteServico(relogio);
        var revisao = store.Criar("dono", Dados())!;

        relogio.Agora += DevolucoesHttpAssistenteServico.Validade;
        Assert.Null(store.Obter("dono", revisao.Id));
        Assert.Equal(ResultadoConsumoDevolucao.Ausente,
            store.Consumir("dono", revisao.Id, revisao.Versao, out _));
    }

    [Fact]
    public void NovaRevisaoInvalidaAnteriorSemReusarChave()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var dados = Dados();
        var anterior = store.Criar("dono", dados)!;
        var nova = store.Criar("dono", dados with { Quantidade = 2 })!;

        Assert.NotEqual(anterior.Id, nova.Id);
        Assert.Null(store.Obter("dono", anterior.Id));
        Assert.Equal(ResultadoConsumoDevolucao.Ausente,
            store.Consumir("dono", anterior.Id, anterior.Versao, out _));
        Assert.Equal(2, nova.Dados.Quantidade);
    }

    [Fact]
    public void NovaRevisaoNaoInvalidaRevisaoDeOutroUsuario()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var dados = Dados();
        var a = store.Criar("a", dados)!;
        var b = store.Criar("b", dados)!;
        Assert.Equal(a, store.Obter("a", a.Id));
        Assert.Equal(b, store.Obter("b", b.Id));
        Assert.NotEqual(a.Id, b.Id);
    }

    [Fact]
    public void DescarteLiberaVagaSemGravar()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var revisoes = Enumerable.Range(1, DevolucoesHttpAssistenteServico.MaximoPorUsuario)
            .Select(i => store.Criar("dono", Dados(i))!).ToArray();

        Assert.Null(store.Criar("dono", Dados(100)));
        Assert.Equal(ResultadoConsumoDevolucao.Ok,
            store.Descartar("dono", revisoes[0].Id, revisoes[0].Versao));
        Assert.NotNull(store.Criar("dono", Dados(100)));
    }

    [Fact]
    public void LimiteGlobalEExpiracao()
    {
        var relogio = new Relogio();
        using var store = new DevolucoesHttpAssistenteServico(relogio);

        for (var i = 0; i < DevolucoesHttpAssistenteServico.MaximoGlobal; i++)
            Assert.NotNull(store.Criar($"usuario-{i}", Dados(i + 1)));

        Assert.Null(store.Criar("mais-um", Dados(100)));
        relogio.Agora += DevolucoesHttpAssistenteServico.Validade;
        Assert.NotNull(store.Criar("mais-um", Dados(100)));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(2, 0)]
    [InlineData(2, -1)]
    [InlineData(2, 3)]
    public void BloqueiaSaldoOuQuantidadeInvalida(int saldo, int quantidade)
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var dados = Dados() with { SaldoPendente = saldo, Quantidade = quantidade };
        Assert.Throws<ArgumentException>(() => store.Criar("dono", dados));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void BloqueiaProdutoInvalido(int produtoId)
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        Assert.Throws<ArgumentException>(() =>
            store.Criar("dono", Dados() with { ProdutoId = produtoId }));
    }

    [Fact]
    public void BloqueiaProdutoSemNome()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        Assert.Throws<ArgumentException>(() =>
            store.Criar("dono", Dados() with { NomeProduto = " " }));
    }

    [Fact]
    public void AceitaDevolucaoParcialEIntegral()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        var parcial = store.Criar("dono", Dados())!;
        Assert.Equal(1, parcial.Dados.Quantidade);
        Assert.Equal(2, parcial.Dados.SaldoPendente);
        var integral = store.Criar("dono", Dados() with { Quantidade = 2 })!;
        Assert.Equal(integral.Dados.SaldoPendente, integral.Dados.Quantidade);
    }

    [Fact]
    public void BloqueiaEmprestimoSemChaveDeSincronizacao()
    {
        using var store = new DevolucoesHttpAssistenteServico(new Relogio());
        Assert.Throws<ArgumentException>(() =>
            store.Criar("dono", Dados() with { EmprestimoIdSincronizacao = Guid.Empty }));
    }

    [Theory]
    [InlineData("quantidade")]
    [InlineData("produtoId")]
    [InlineData("saldoConferido")]
    [InlineData("recebido")]
    [InlineData("clienteId")]
    [InlineData("emprestimoId")]
    [InlineData("idSincronizacao")]
    [InlineData("pedido")]
    public void ContratoDeConfirmacaoNaoAceitaAlteracaoDosDados(string campo)
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["DevolucaoId"] = Guid.NewGuid(),
            ["Versao"] = 1,
            ["Confirmado"] = true,
            [campo] = 123
        });

        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<ConfirmarDevolucaoHttpDto>(
                json, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    [Fact]
    public void ConfirmacaoSemDeclaracaoExplicitaComecaFalsa()
    {
        Assert.False(new ConfirmarDevolucaoHttpDto().Confirmado);
        Assert.False(new PrepararDevolucaoHttpDto().Recebido);
        Assert.False(new ConsultarEmprestimosDevolucaoHttpDto().ClienteConfirmado);
    }

    [Theory]
    [InlineData(0, 4, 1, 2, 1)]
    [InlineData(2, 0, 1, 2, 1)]
    [InlineData(2, 4, 0, 2, 1)]
    [InlineData(2, 4, 1, 0, 1)]
    [InlineData(2, 4, 1, 2, 0)]
    public void DtoDeRevisaoExigeIdentificadoresSaldoEQuantidadePositivos(
        int clienteId, int emprestimoId, int produtoId, int saldo, int quantidade)
    {
        var dto = new PrepararDevolucaoHttpDto
        {
            ClienteId = clienteId,
            EmprestimoId = emprestimoId,
            ProdutoId = produtoId,
            SaldoConferido = saldo,
            Quantidade = quantidade
        };
        Assert.False(Validator.TryValidateObject(dto,
            new ValidationContext(dto), new List<ValidationResult>(), true));
    }

    [Theory]
    [InlineData("idSincronizacao")]
    [InlineData("dataDevolucao")]
    [InlineData("saldoPendente")]
    [InlineData("responsavelId")]
    public void RevisaoNaoAceitaCamposQuePertencemAoServidor(string campo)
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["ClienteId"] = 2,
            ["EmprestimoId"] = 4,
            ["ProdutoId"] = 1,
            ["SaldoConferido"] = 2,
            ["Quantidade"] = 1,
            [campo] = 123
        });
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<PrepararDevolucaoHttpDto>(
                json, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

}
