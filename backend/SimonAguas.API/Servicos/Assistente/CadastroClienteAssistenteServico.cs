using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Assistente;

namespace SimonAguas.API.Servicos.Assistente;

// Não grava clientes nem encaminha dados locais ao Gemini.
public sealed class CadastroClienteAssistenteServico(
    SimonAguasContexto banco, ConsultaClienteAssistenteServico consulta)
{
    public static RascunhoClienteAssistenteDto Criar(InterpretacaoPedidoDto pedido,
        string? nomeManual = null, string? telefoneManual = null)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return new(
            string.IsNullOrWhiteSpace(nomeManual) ? pedido.Cliente : nomeManual,
            string.IsNullOrWhiteSpace(telefoneManual) ? pedido.Telefone : telefoneManual,
            pedido.Endereco, null,
            pedido.ModalidadeRecebimento switch
            {
                "entrega" => true,
                "retirada" => false,
                _ => null
            });
    }

    public async Task<RevisaoCadastroClienteAssistenteDto> RevisarAsync(
        RascunhoClienteAssistenteDto rascunho, CancellationToken token = default, int? ignorarClienteId = null)
    {
        ArgumentNullException.ThrowIfNull(rascunho);
        token.ThrowIfCancellationRequested();
        var pendencias = new List<string>();
        var avisos = new List<string>();
        var nome = Limpar(rascunho.Nome);
        var telefone = Limpar(rascunho.Telefone);
        var endereco = Limpar(rascunho.Endereco);
        var referencia = Limpar(rascunho.PontoReferencia);
        // Limites do modelo EF: nome 100, telefone 20, endereço e referência 250.
        bool nomeValido = nome is { Length: >= 2 and <= 100 } &&
            nome.Any(char.IsLetter) && !TemControle(rascunho.Nome);
        if (!nomeValido)
            pendencias.Add("Informe um nome válido de 2 a 100 caracteres.");

        string? telefoneNormalizado = null;
        bool telefoneValido = telefone is null || (telefone.Length <= 40 &&
            !TemControle(rascunho.Telefone) &&
            (telefoneNormalizado = ConsultaClienteAssistenteServico.NormalizarTelefone(telefone)) is not null);
        if (!telefoneValido)
            pendencias.Add("Confira o telefone completo com DDD.");
        else if (telefone is null)
            avisos.Add("Telefone não informado. Confirme se há outro meio de identificar o cliente.");

        bool enderecoValido = endereco is null ||
            (endereco.Length <= 250 && !TemControle(rascunho.Endereco));
        if (!enderecoValido)
            pendencias.Add("Confira o endereço (máximo de 250 caracteres).");
        if (!rascunho.Entrega.HasValue)
            pendencias.Add("Confirme se o pedido é para entrega ou retirada.");
        if (rascunho.Entrega == true && endereco is null)
            pendencias.Add("Informe o endereço para entrega.");
        if (referencia?.Length > 250 || TemControle(rascunho.PontoReferencia))
            pendencias.Add("Confira o ponto de referência (máximo de 250 caracteres).");
        else if (rascunho.Entrega == true && referencia is null)
            avisos.Add("Ponto de referência não informado (opcional).");

        ResultadoBuscaClienteDto? busca = null;
        if (nomeValido && telefoneValido)
        {
            busca = await consulta.BuscarAsync(nome, telefoneNormalizado, token, ignorarClienteId);
            if (busca.Situacao != "nao_encontrado")
                pendencias.Add("Revise os possíveis cadastros existentes antes de criar um novo.");
        }

        int mesmoEndereco = 0;
        if (enderecoValido && endereco is not null)
        {
            var normalizado = ConsultaClienteAssistenteServico.NormalizarNome(endereco);
            if (normalizado.Length > 0)
            {
                var enderecos = await banco.Clientes.AsNoTracking()
                    .Where(c => c.Endereco != null && (ignorarClienteId == null || c.Id != ignorarClienteId))
                    .Select(c => c.Endereco).ToListAsync(token);
                mesmoEndereco = enderecos.Count(e =>
                    ConsultaClienteAssistenteServico.NormalizarNome(e) == normalizado);
                if (mesmoEndereco > 0)
                    avisos.Add("Há cadastro(s) com o mesmo endereço. Pode ser outra pessoa da residência; confira antes de prosseguir.");
            }
        }
        var dados = new RascunhoClienteAssistenteDto(nome,
            telefoneValido ? telefoneNormalizado : telefone, endereco, referencia, rascunho.Entrega);
        return new(dados, busca, mesmoEndereco, pendencias, avisos);
    }

    private static string? Limpar(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static bool TemControle(string? valor) =>
        valor?.Any(char.IsControl) == true;
}
