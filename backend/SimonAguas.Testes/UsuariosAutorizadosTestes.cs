using SimonAguas.API.Dados;
using Xunit;

namespace SimonAguas.Testes;

public class UsuariosAutorizadosTestes
{
    [Fact]
    public void ProducaoSemListaNaoAutorizaNinguem()
    {
        var regra = new UsuariosAutorizados(null, false);
        Assert.False(regra.TemContas);
        Assert.False(regra.Permitido("operador-demo"));
        Assert.False(regra.Permitido("simonaguas"));
        Assert.False(regra.Permitido(null));
    }

    [Fact]
    public void ListaNormalizadaNaoLiberaContasNaoConfiguradas()
    {
        var regra = new UsuariosAutorizados(" Operador-A, Operador-B , operador-a ", false);
        Assert.True(regra.TemContas);
        Assert.True(regra.Permitido(" OPERADOR-A "));
        Assert.True(regra.Permitido("operador-b"));
        Assert.False(regra.Permitido("operador"));
        Assert.False(regra.Permitido("simonaguas"));
    }

    [Fact]
    public void ContaDemoExisteSomenteEmDesenvolvimento()
    {
        Assert.True(new UsuariosAutorizados(null, true).Permitido("simonaguas"));
        Assert.Throws<InvalidOperationException>(() => new UsuariosAutorizados("simonaguas", false));
        Assert.Throws<InvalidOperationException>(() => new UsuariosAutorizados("operador *", false));
    }
}
