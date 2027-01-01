using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using SimonAguas.API.Controllers;
using SimonAguas.API.Servicos.Assistente;
using Xunit;

namespace SimonAguas.Testes.Assistente;

public sealed class ConsumoHttpAssistenteTestes
{
    [Fact]
    public async Task ConsultaExibeLimitesReaisSemReservarCota()
    {
        var config = Options.Create(new ConfiguracaoGemini
        {
            LimiteRequisicoesPorDia = 450,
            LimiteRequisicoesPorMinuto = 12
        });
        using var consumo = new ControladorConsumoGemini(config);
        using (await consumo.AdquirirPermissaoAsync()) { }

        var controller = Criar(consumo, config);
        for (int i = 0; i < 3; i++)
        {
            var ok = Assert.IsType<OkObjectResult>(controller.Consultar());
            var dto = Assert.IsType<AssistenteConsumoController.ConsumoAssistenteDto>(ok.Value);
            Assert.Equal(1, dto.RequisicoesHoje);
            Assert.Equal(449, dto.RequisicoesRestantesHoje);
            Assert.Equal(450, dto.LimiteRequisicoesPorDia);
            Assert.Equal(1, dto.RequisicoesUltimoMinuto);
            Assert.Equal(11, dto.RequisicoesRestantesMinuto);
            Assert.Equal(12, dto.LimiteRequisicoesPorMinuto);
        }
        Assert.Equal(1, consumo.ConsultarConsumo().RequisicoesHoje);
    }

    [Fact]
    public async Task CotaEsgotadaContinuaConsultavel()
    {
        var config = Options.Create(new ConfiguracaoGemini
        {
            LimiteRequisicoesPorDia = 1,
            LimiteRequisicoesPorMinuto = 1
        });
        using var consumo = new ControladorConsumoGemini(config);
        using (await consumo.AdquirirPermissaoAsync()) { }

        var ok = Assert.IsType<OkObjectResult>(Criar(consumo, config).Consultar());
        var dto = Assert.IsType<AssistenteConsumoController.ConsumoAssistenteDto>(ok.Value);
        Assert.Equal(1, dto.RequisicoesHoje);
        Assert.Equal(0, dto.RequisicoesRestantesHoje);
        Assert.Equal(0, dto.RequisicoesRestantesMinuto);
    }

    [Fact]
    public void ConsultaExigeIdentidadeEPermaneceRestritaAoBeta()
    {
        var config = Options.Create(new ConfiguracaoGemini());
        using var consumo = new ControladorConsumoGemini(config);
        var controller = Criar(consumo, config);
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        Assert.IsType<UnauthorizedResult>(controller.Consultar());
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "teste")], "teste"));
        Assert.IsType<UnauthorizedResult>(controller.Consultar());
        Assert.IsType<NotFoundResult>(Criar(consumo, config, "Production").Consultar());
    }

    private static AssistenteConsumoController Criar(
        ControladorConsumoGemini consumo, IOptions<ConfiguracaoGemini> config,
        string ambiente = "Development") =>
        new(new Ambiente { EnvironmentName = ambiente }, consumo, config)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, "teste")], "teste"))
                }
            }
        };

    private sealed class Ambiente : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "SimonAguas";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
