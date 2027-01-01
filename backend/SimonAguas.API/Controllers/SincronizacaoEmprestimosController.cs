using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Emprestimos;
using SimonAguas.API.Servicos;

namespace SimonAguas.API.Controllers;

// Somente uma origem. Antes da primeira carga, basta a chave da venda e o produto.
public sealed record DevolucaoOfflineDto(Guid IdSincronizacao, int ClienteId, int ProdutoId,
    int Quantidade, int SaldoEsperado, DateTimeOffset? DataDevolucao,
    Guid? EmprestimoIdSincronizacao = null, Guid? VendaIdSincronizacao = null);

[ApiController]
[Authorize]
[Route("api/sincronizacao/emprestimos")]
[Consumes("application/json")]
public sealed class SincronizacaoEmprestimosController(
    SimonAguasContexto banco, EmprestimoServico servico) : ControllerBase
{
    [HttpPost("anotacoes")]
    public async Task<IActionResult> Anotar(AnotacaoDto dto) =>
        await Responder(await servico.AnotarAsync(dto), dto.IdSincronizacao);

    [HttpPost("devolucoes")]
    public async Task<IActionResult> Devolver(DevolucaoOfflineDto dto)
    {
        if (dto.IdSincronizacao == Guid.Empty || dto.ClienteId <= 0 || dto.ProdutoId <= 0 ||
            dto.Quantidade <= 0 || dto.SaldoEsperado < dto.Quantidade ||
            dto.DataDevolucao is not DateTimeOffset data || data.UtcDateTime.Year < 1000 ||
            data.UtcDateTime > DateTime.UtcNow ||
            dto.EmprestimoIdSincronizacao.HasValue == dto.VendaIdSincronizacao.HasValue ||
            dto.EmprestimoIdSincronizacao == Guid.Empty || dto.VendaIdSincronizacao == Guid.Empty)
            return BadRequest(new { codigo = "dados_invalidos",
                mensagem = "Confira origem, identificadores, quantidade, saldo e data da devolução." });

        var consulta = banco.EmprestimosGarrafao.AsNoTracking();
        if (dto.EmprestimoIdSincronizacao is Guid chave)
            consulta = consulta.Where(e => e.IdSincronizacao == chave);
        else
            consulta = consulta.Where(e => e.Venda != null &&
                e.Venda.IdSincronizacao == dto.VendaIdSincronizacao && e.ProdutoId == dto.ProdutoId);

        var alvo = await consulta.Select(e => new { e.Id, e.ClienteId, e.ProdutoId }).SingleOrDefaultAsync();
        if (alvo == null)
        {
            if (dto.VendaIdSincronizacao is Guid venda &&
                await banco.Vendas.AsNoTracking().AnyAsync(v => v.IdSincronizacao == venda))
                return Conflict(new { codigo = "sem_emprestimo_da_marca",
                    mensagem = "Não há empréstimo dessa marca na venda. Confira a operação." });
            return Conflict(new { codigo = "origem_pendente",
                mensagem = "Sincronize a venda ou anotação de origem antes da devolução." });
        }
        if (alvo.ClienteId != dto.ClienteId || alvo.ProdutoId != dto.ProdutoId)
            return Conflict(new { codigo = "origem_divergente",
                mensagem = "Confira o cliente e a marca do empréstimo." });

        var registro = new DevolverDto(dto.IdSincronizacao, dto.ProdutoId, dto.Quantidade, data);
        var resultado = await servico.DevolverAsync(alvo.Id, registro, dto.SaldoEsperado);
        return await Responder(resultado, dto.IdSincronizacao);
    }

    private async Task<IActionResult> Responder(ResultadoEmprestimo r, Guid chave)
    {
        if (r.EmprestimoId is not int id)
            return StatusCode(r.Codigo, new { codigo = "conferir_operacao", mensagem = r.Erro });
        var e = await banco.EmprestimosGarrafao.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Id, x.IdSincronizacao, x.ClienteId, x.ProdutoId, x.Saldo }).SingleAsync();
        return StatusCode(r.Codigo, new { jaExistia = r.Codigo == 200, idSincronizacao = chave, emprestimo = e });
    }
}
