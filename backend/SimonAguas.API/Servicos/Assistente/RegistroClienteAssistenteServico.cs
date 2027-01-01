using System.Data;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.DTOs.Clientes;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos.Assistente;

// Entrada interna após confirmação humana. Não expor diretamente como endpoint.
// Em produção o futuro chamador deverá estar autenticado e autorizado.
public sealed class RegistroClienteAssistenteServico(
    SimonAguasContexto banco, CadastroClienteAssistenteServico cadastro,
    ClienteCadastroServico oficial)
{
    public async Task<ResultadoConfirmacaoClienteDto> RegistrarAsync(
        RevisaoCadastroClienteAssistenteDto revisaoConfirmada,
        Guid idConfirmacao, bool confirmou, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(revisaoConfirmada);
        token.ThrowIfCancellationRequested();
        if (!confirmou || idConfirmacao == Guid.Empty || !revisaoConfirmada.RevisaoCompleta)
            return new("revisao_pendente", "Confirme uma revisão completa antes de cadastrar.", null);

        var dados = revisaoConfirmada.Dados;

        // Serializável no MySQL: a busca de duplicidades e o INSERT fazem parte
        // da mesma transação. InMemory é apenas para os testes unitários.
        await using var transacao = banco.Database.IsRelational()
            ? await banco.Database.BeginTransactionAsync(IsolationLevel.Serializable, token)
            : null;

        // Primeiro verifica o identificador estável da confirmação. Um reenvio
        // legítimo retorna o mesmo cliente, nunca altera seus dados.
        var anterior = await banco.Clientes.AsNoTracking()
            .SingleOrDefaultAsync(c => c.IdSincronizacao == idConfirmacao, token);
        if (anterior is not null)
        {
            if (!Corresponde(anterior, dados) || !anterior.Ativo)
                return new("conflito", "O cadastro associado à confirmação mudou ou foi desativado.", null);
            if (transacao is not null) await transacao.CommitAsync(token);
            return Confirmado(anterior, dados.Entrega, "ja_cadastrado");
        }

        var atual = await cadastro.RevisarAsync(dados, token);
        if (!atual.RevisaoCompleta || atual.Dados != dados ||
            atual.CadastrosComMesmoEndereco != revisaoConfirmada.CadastrosComMesmoEndereco)
            return new("cadastro_alterado", "A busca ou os dados mudaram. Revise novamente antes de gravar.", null);

        var resultado = await oficial.CriarAsync(new CriarClienteDto
        {
            IdSincronizacao = idConfirmacao,
            Nome = dados.Nome!,
            Telefone = dados.Telefone,
            Endereco = dados.Endereco,
            PontoReferencia = dados.PontoReferencia
        }, token);

        if (resultado.Erro is not null || resultado.Cliente is null)
            return new("erro", resultado.Erro ?? "Não foi possível cadastrar.", null);
        if (!Corresponde(resultado.Cliente, dados) || !resultado.Cliente.Ativo)
            return new("conflito", "O cadastro encontrado não corresponde aos dados confirmados.", null);
        if (transacao is not null) await transacao.CommitAsync(token);

        return Confirmado(resultado.Cliente, dados.Entrega,
            resultado.JaExistia ? "ja_cadastrado" : "cadastrado");
    }

    private static bool Corresponde(Cliente c, RascunhoClienteAssistenteDto d) =>
        c.Nome == d.Nome && c.Telefone == d.Telefone &&
        c.Endereco == d.Endereco && c.PontoReferencia == d.PontoReferencia;

    private static ResultadoConfirmacaoClienteDto Confirmado(Cliente c, bool? entrega, string situacao) =>
        new(situacao, situacao == "cadastrado" ? "Cliente cadastrado com sucesso." :
            "O cliente já foi cadastrado nesta confirmação.",
            new ClienteConfirmadoDto(c.Id, c.Nome, c.Endereco, c.PontoReferencia)
            {
                EntregaConfirmada = entrega
            });
}
