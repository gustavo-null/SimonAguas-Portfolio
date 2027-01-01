using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class ConfiguracaoAcessoAssistenteTestes
{
    private sealed class Ambiente : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Testes";
        public string EnvironmentName { get; set; } = "Production";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Theory]
    [InlineData("Development", false, true)]
    [InlineData("Development", true, true)]
    [InlineData("Production", false, false)]
    [InlineData("Production", true, true)]
    [InlineData("Staging", false, false)]
    [InlineData("Staging", true, false)]
    [InlineData("Desconhecido", true, false)]
    public void AmbienteEAtivacaoExplicita(string nome, bool habilitado, bool esperado)
    {
        var ambiente = new Ambiente { EnvironmentName = nome };
        var config = Options.Create(new ConfiguracaoAcessoAssistente { HabilitadoEmProducao = habilitado });
        Assert.Equal(esperado, ConfiguracaoAcessoAssistente.Permitido(ambiente, config));
    }

    [Fact]
    public void AusenciaDeConfiguracaoMantemProducaoBloqueada()
    {
        Assert.False(ConfiguracaoAcessoAssistente.Permitido(new Ambiente(), null));
        Assert.False(ConfiguracaoAcessoAssistente.Permitido(new Ambiente(),
            Options.Create(new ConfiguracaoAcessoAssistente())));
    }
}
