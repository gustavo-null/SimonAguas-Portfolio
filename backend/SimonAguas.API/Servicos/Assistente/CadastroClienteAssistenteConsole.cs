using Microsoft.Extensions.DependencyInjection;
using SimonAguas.API.DTOs.Assistente;

namespace SimonAguas.API.Servicos.Assistente;

public static class CadastroClienteAssistenteConsole
{
    public static async Task<ClienteConfirmadoDto?> ExecutarAsync(IServiceProvider servicos,
        RascunhoClienteAssistenteDto dados, bool permitirGravar = false)
    {
        Console.WriteLine(permitirGravar ? "=== CADASTRO ASSISTIDO (BANCO LOCAL) ===" :
            "=== CADASTRO ASSISTIDO (SOMENTE PRÉVIA) ===");
        Console.WriteLine("Confira os dados extraídos. Enter mantém o campo; '-' limpa.");
        while (true)
        {
            await using var escopo = servicos.CreateAsyncScope();
            var servico = escopo.ServiceProvider.GetRequiredService<CadastroClienteAssistenteServico>();
            var revisao = await servico.RevisarAsync(dados);
            dados = revisao.Dados;
            Console.WriteLine();
            Console.WriteLine($"Nome: {Seguro(dados.Nome)}");
            Console.WriteLine($"Telefone: {Seguro(dados.Telefone)}");
            Console.WriteLine($"Endereço: {Seguro(dados.Endereco)}");
            Console.WriteLine($"Ponto de referência: {Seguro(dados.PontoReferencia)}");
            Console.WriteLine($"Recebimento: {(dados.Entrega == true ? "Entrega" : dados.Entrega == false ? "Retirada" : "Pendente")}");
            if (revisao.Busca is { } busca)
            {
                Console.WriteLine($"Busca: {Seguro(busca.Mensagem)}");
                foreach (var c in busca.Candidatos)
                    Console.WriteLine($"ID {c.Id} - {Seguro(c.Nome)} | {Seguro(c.TelefoneMascarado)} | {(c.Ativo ? "Ativo" : "Inativo")} | {c.Correspondencia}");
                if (busca.TotalCandidatos > busca.Candidatos.Count)
                    Console.WriteLine($"Exibindo {busca.Candidatos.Count} de {busca.TotalCandidatos}. Refine os dados.");
            }
            Console.WriteLine($"Pendências: {revisao.Pendencias.Count}");
            foreach (var p in revisao.Pendencias) Console.WriteLine($"- {p}");
            foreach (var a in revisao.Avisos) Console.WriteLine($"Atenção: {a}");

            Console.WriteLine("1 - Editar nome");
            Console.WriteLine("2 - Editar telefone");
            Console.WriteLine("3 - Editar endereço");
            Console.WriteLine("4 - Editar ponto de referência");
            Console.WriteLine("5 - Confirmar entrega ou retirada");
            Console.WriteLine("6 - Selecionar cliente existente");
            Console.WriteLine(permitirGravar ? "7 - Cadastrar cliente no banco local" :
                "7 - Finalizar revisão do novo cadastro");
            Console.WriteLine("0 - Descartar / voltar");
            Console.Write("Escolha: ");
            switch (Console.ReadLine()?.Trim())
            {
                case "1": dados = dados with { Nome = Ler("Nome", dados.Nome) }; break;
                case "2": dados = dados with { Telefone = Ler("Telefone com DDD", dados.Telefone) }; break;
                case "3": dados = dados with { Endereco = Ler("Endereço", dados.Endereco) }; break;
                case "4": dados = dados with { PontoReferencia = Ler("Ponto de referência", dados.PontoReferencia) }; break;
                case "5":
                    Console.Write("1 - Entrega | 2 - Retirada | Enter - manter: ");
                    dados = dados with { Entrega = Console.ReadLine()?.Trim() switch
                    {
                        "1" => true, "2" => false, _ => dados.Entrega
                    }};
                    break;
                case "6":
                    var resultado = revisao.Busca;
                    if (resultado is null || resultado.Situacao is not ("candidato_unico" or "ambiguo"))
                    {
                        Console.WriteLine("Não há candidato selecionável. Confira primeiro a identificação.");
                        break;
                    }
                    Console.Write("ID do cliente existente: ");
                    if (!int.TryParse(Console.ReadLine(), out var id)) break;
                    var consulta = escopo.ServiceProvider.GetRequiredService<ConsultaClienteAssistenteServico>();
                    var confirmado = await consulta.ConfirmarAsync(resultado, id, incluirEndereco: true);
                    Console.WriteLine(confirmado.Mensagem);
                    if (confirmado.Cliente is not null) return confirmado.Cliente;
                    break;
                case "7":
                    if (!revisao.RevisaoCompleta)
                    {
                        Console.WriteLine("Resolva as pendências antes de finalizar.");
                        break;
                    }
                    if (permitirGravar)
                    {
                        Console.WriteLine("O cliente será gravado no banco local. Nenhuma venda será registrada.");
                        Console.Write("Digite CADASTRAR para confirmar a gravação: ");
                        if (Console.ReadLine()?.Trim() != "CADASTRAR")
                        {
                            Console.WriteLine("Gravação não confirmada.");
                            break;
                        }
                        try
                        {
                            await using var gravacao = servicos.CreateAsyncScope();
                            var registro = gravacao.ServiceProvider
                                .GetRequiredService<RegistroClienteAssistenteServico>();
                            var gravado = await registro.RegistrarAsync(revisao, Guid.NewGuid(), true);
                            Console.WriteLine(gravado.Mensagem);
                            if (gravado.Cliente is { } cliente)
                            {
                                Console.WriteLine($"Cliente ID {cliente.Id}: {Seguro(cliente.Nome)}");
                                return cliente;
                            }
                        }
                        catch (Exception)
                        {
                            // Se houver falha de rede ou commit, não presumir que nada foi gravado.
                            Console.WriteLine("Não foi possível confirmar o resultado da gravação. Consulte o cadastro antes de tentar novamente.");
                            return null;
                        }
                        break;
                    }

                    Console.Write("Confirma os dados e verificou os avisos acima? (s/N): ");
                    if (Console.ReadLine()?.Trim().Equals("s", StringComparison.OrdinalIgnoreCase) != true)
                        break;
                    // Releia o banco depois da confirmação. Não cria ID fictício.
                    await using (var conferindo = servicos.CreateAsyncScope())
                    {
                        var final = await conferindo.ServiceProvider
                            .GetRequiredService<CadastroClienteAssistenteServico>().RevisarAsync(dados);
                        if (!final.RevisaoCompleta || final.CadastrosComMesmoEndereco != revisao.CadastrosComMesmoEndereco)
                        {
                            Console.WriteLine("Os resultados da busca mudaram. Confira novamente.");
                            break;
                        }
                    }
                    Console.WriteLine("CADASTRO REVISADO — nenhum cliente foi criado.");
                    Console.WriteLine("O registro definitivo será integrado ao fluxo oficial; a venda permanece sem cliente vinculado.");
                    return null;
                case "0":
                case "sair":
                case null:
                    Console.WriteLine("Prévia de cadastro descartada.");
                    return null;
                default:
                    Console.WriteLine("Escolha uma opção válida.");
                    break;
            }
        }
    }

    private static string? Ler(string campo, string? atual)
    {
        Console.Write($"{campo}: ");
        var valor = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(valor)) return atual;
        return valor.Trim() == "-" ? null : valor.Trim();
    }

    private static string Seguro(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? "Não informado" :
            new string(texto.Where(c => !char.IsControl(c)).ToArray());
}
