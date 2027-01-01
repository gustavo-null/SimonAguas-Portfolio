using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public class LimpezaTextoOcrAssistenteTestes
{
    private readonly LimpezaTextoOcrAssistente _servico = new();

    [Fact]
    public void RemoveSeparadorHoje()
    {
        var resultado = _servico.Limpar(
            "Hoje\nManda duas águas");

        Assert.Equal("Manda duas águas", resultado);
    }

    [Fact]
    public void RemoveSeparadorOntem()
    {
        var resultado = _servico.Limpar(
            "Ontem\nVou pagar amanhã");

        Assert.Equal("Vou pagar amanhã", resultado);
    }

    [Fact]
    public void RemoveInterfaceDoWhatsapp()
    {
        var resultado = _servico.Limpar(
            "fico devendo 00:43 4\n" +
            "( Mensagem O\n< 6) IO");

        Assert.Equal("fico devendo", resultado);
    }

    [Fact]
    public void PreservaHorarioDeEntrega()
    {
        var resultado = _servico.Limpar(
            "Entrega amanhã às 08:30");

        Assert.Equal(
            "Entrega amanhã às 08:30", resultado);
    }

    [Fact]
    public void PreservaValores()
    {
        var resultado = _servico.Limpar(
            "Vou pagar R$ 12,00 no Pix");

        Assert.Equal(
            "Vou pagar R$ 12,00 no Pix", resultado);
    }

    [Fact]
    public void PreservaCorrecaoDeQuantidade()
    {
        var resultado = _servico.Limpar(
            "Manda duas águas\n" +
            "Ah, manda três em vez de duas");

        Assert.Contains(
            "manda três em vez de duas", resultado);
    }

    [Fact]
    public void PreservaEndereco()
    {
        var resultado = _servico.Limpar(
            "Rua das Flores, 85, perto da praça");

        Assert.Equal(
            "Rua das Flores, 85, perto da praça",
            resultado);
    }

    [Fact]
    public void NormalizaEspacos()
    {
        var resultado = _servico.Limpar(
            "  Manda    duas   águas  ");

        Assert.Equal("Manda duas águas", resultado);
    }

    [Fact]
    public void PreservaQuantidadeIsolada()
    {
        Assert.Equal("3", _servico.Limpar("3"));
    }

    [Fact]
    public void PreservaHorarioIsoladoSemInterface()
    {
        Assert.Equal("08:30", _servico.Limpar("08:30"));
    }

    [Fact]
    public void PreservaMensagemLegitima()
    {
        var resultado = _servico.Limpar(
            "Mandei uma mensagem ontem");

        Assert.Equal(
            "Mandei uma mensagem ontem", resultado);
    }

    [Fact]
    public void AceitaTextoVazio()
    {
        Assert.Equal("", _servico.Limpar(""));
    }

    [Fact]
    public void RejeitaTextoExcessivo()
    {
        Assert.Throws<InvalidDataException>(
            () => _servico.Limpar(
                new string('a', 20001)));
    }

    [Fact]
    public void RemoveRodapeRealDoWhatsapp()
    {
        var resultado = _servico.Limpar(
            "Vou devolver só dois garrafões vazios, o outro\n" +
            "fico devendo 00:43 4\n" +
            "(P Mensagem O (9) O\n" +
            "< 6) IO");

        Assert.Equal(
            "Vou devolver só dois garrafões vazios, o outro\n" +
            "fico devendo",
            resultado);
    }

    [Fact]
    public void PreservaFraseComPalavraMensagem()
    {
        const string texto =
            "Manda uma mensagem quando chegar";

        Assert.Equal(texto, _servico.Limpar(texto));
    }
}
