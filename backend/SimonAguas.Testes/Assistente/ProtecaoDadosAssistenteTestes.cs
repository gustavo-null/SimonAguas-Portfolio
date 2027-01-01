using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public class ProtecaoDadosAssistenteTestes
{
    private readonly ProtecaoDadosAssistente _servico = new();

    [Theory]
    [InlineData("(88) 90000-0002", "TELEFONE")]
    [InlineData("+55 88 90000-0002", "TELEFONE")]
    [InlineData("88900000002", "TELEFONE")]
    [InlineData("123.456.789-00", "DOCUMENTO")]
    [InlineData("12.345.678/0001-00", "DOCUMENTO")]
    [InlineData("cliente@example.com", "EMAIL")]
    [InlineData("Rua das Flores, 85", "ENDERECO")]
    [InlineData("Avenida Central, 100", "ENDERECO")]
    [InlineData("perto da praça", "REFERENCIA")]
    [InlineData(
        "12345678-1234-1234-1234-123456789abc",
        "CHAVE_PIX")]
    public void ProtegeDadoPessoal(
        string original,
        string tipo)
    {
        var resultado = _servico.Proteger(original);

        Assert.DoesNotContain(
            original, resultado.TextoProtegido);

        Assert.Contains(
            $"[{tipo}_01]", resultado.TextoProtegido);

        var dado = Assert.Single(
            resultado.DadosProtegidos);

        Assert.Equal(original, dado.ValorOriginal);
        Assert.Equal(tipo, dado.Tipo);
    }

    [Theory]
    [InlineData("CPF: 00000000000", "00000000000", "DOCUMENTO")]
    [InlineData("CEP 00000-000", "00000-000", "ENDERECO")]
    [InlineData("CEP: 00000000", "00000000", "ENDERECO")]
    public void ProtegeIdentificadoresComRotulo(string texto, string original, string tipo)
    {
        var resultado = _servico.Proteger(texto);
        Assert.DoesNotContain(original, resultado.TextoProtegido);
        Assert.Equal(tipo, Assert.Single(resultado.DadosProtegidos).Tipo);
    }

    [Fact]
    public void ProtegeNomeApresentado()
    {
        var resultado = _servico.Proteger(
            "Aqui é Luiza Fictícia. Quero duas águas.");

        Assert.DoesNotContain(
            "Luiza Fictícia", resultado.TextoProtegido);

        Assert.Contains(
            "[CLIENTE_01]", resultado.TextoProtegido);

        Assert.Contains(
            "Quero duas águas", resultado.TextoProtegido);
    }

    [Theory]
    [InlineData("Gostaria de adicionar uma nova compradora chamada Larissa Teste 2027, que mora na Rua das Flores, número 85.")]
    [InlineData("Nome: Larissa Teste 2027\nTelefone: 88900000009")]
    [InlineData("Cliente:Larissa Teste 2027 quer duas águas.")]
    public void ProtegeNomeComSufixoNumericoSemPerderInstrucao(string texto)
    {
        var resultado = _servico.Proteger(texto, ["Larissa Teste"]);
        var nome = Assert.Single(resultado.DadosProtegidos.Where(d => d.Tipo == "CLIENTE"));
        Assert.Equal("Larissa Teste 2027", nome.ValorOriginal);
        Assert.DoesNotContain("Larissa", resultado.TextoProtegido);
        Assert.DoesNotContain("2027", resultado.TextoProtegido);
        if (texto.Contains("quer duas águas"))
            Assert.Contains("quer duas águas", resultado.TextoProtegido);
        if (texto.Contains("Rua das Flores"))
        {
            Assert.DoesNotContain("Rua das Flores", resultado.TextoProtegido);
            Assert.Contains(resultado.DadosProtegidos, d => d.Tipo == "ENDERECO");
        }
    }

    [Theory]
    [InlineData("Camila Teste 2027", "Meu nome é Camila Teste 2027.")]
    [InlineData("Camila Teste 2027", "Meu nome e Camila Teste 2027.")]
    [InlineData("Camila Teste 2027", "Me chamo Camila Teste 2027.")]
    [InlineData("Camila Teste 2027", "Meu nome é\nCamila Teste 2027.")]
    [InlineData("Camila Teste", "Meu nome é Camila Teste.")]
    public void OcultaApresentacaoERepeticaoNoCabecalhoDoPrint(string nome, string apresentacao)
    {
        var texto = nome + "\nBom dia! Pode me cadastrar como nova cliente?\n" + apresentacao +
            "\nEndereço: Rua das Acácias, 120.\nPonto de referência: perto da praça.";
        var resultado = _servico.Proteger(texto);
        var cliente = Assert.Single(resultado.DadosProtegidos.Where(d => d.Tipo == "CLIENTE"));
        Assert.Equal(nome, cliente.ValorOriginal);
        Assert.DoesNotContain(nome, resultado.TextoProtegido);
        Assert.StartsWith(cliente.Identificador, resultado.TextoProtegido);
        Assert.Contains("Pode me cadastrar", resultado.TextoProtegido);
        Assert.Contains(resultado.DadosProtegidos, d => d.Tipo == "REFERENCIA" && d.ValorOriginal == "perto da praça");
    }

    [Fact]
    public void PreservaInformacoesComerciais()
    {
        const string texto =
            "Quero três Demoágua de troca. " +
            "Vou pagar R$ 18,00 no Pix amanhã.";

        var resultado = _servico.Proteger(texto);

        Assert.Equal(texto, resultado.TextoProtegido);
        Assert.Empty(resultado.DadosProtegidos);
    }

    [Fact]
    public void ReutilizaIdentificadorParaMesmoDado()
    {
        var resultado = _servico.Proteger(
            "Telefone (88) 90000-0002\n" +
            "Contato (88) 90000-0002");

        Assert.Single(resultado.DadosProtegidos);

        Assert.Equal(
            "Telefone [TELEFONE_01]\n" +
            "Contato [TELEFONE_01]",
            resultado.TextoProtegido);
    }

    [Fact]
    public void DiferenciaTelefonesDistintos()
    {
        var resultado = _servico.Proteger(
            "(88) 90000-0002\n(88) 90000-0003");

        Assert.Equal(2, resultado.DadosProtegidos.Count);

        Assert.Contains(
            "[TELEFONE_01]", resultado.TextoProtegido);

        Assert.Contains(
            "[TELEFONE_02]", resultado.TextoProtegido);
    }

    [Fact]
    public void EvitaColisaoDeIdentificadores()
    {
        var resultado = _servico.Proteger(
            "[TELEFONE_01] (88) 90000-0002");

        Assert.Contains(
            "[TELEFONE_02]", resultado.TextoProtegido);
    }

    [Fact]
    public void SempreExigeRevisao()
    {
        var resultado = _servico.Proteger(
            "Manda duas águas.");

        Assert.True(resultado.RequerRevisao);
        Assert.False(resultado.EnvioAutorizado);
    }

    [Fact]
    public void NomeInformalNaoAutorizaEnvio()
    {
        var resultado = _servico.Proteger(
            "Dona Maria quer duas águas.");

        Assert.True(resultado.RequerRevisao);
        Assert.False(resultado.EnvioAutorizado);
    }

    [Fact]
    public void RejeitaTextoExcessivo()
    {
        Assert.Throws<InvalidDataException>(
            () => _servico.Proteger(
                new string('a', 20001)));
    }
}
