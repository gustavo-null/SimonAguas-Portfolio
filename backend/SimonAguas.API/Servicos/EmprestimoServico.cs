using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Emprestimos;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos;

public sealed class EmprestimoServico(SimonAguasContexto banco)
{
    // Dias de calendário no fuso de Fortaleza, inclusive quando a meia-noite UTC já passou.
    private static DateOnly Local(DateTime utc) => DateOnly.FromDateTime(utc.AddHours(-3));
    private static DateTime Utc(DateTime data) => DateTime.SpecifyKind(data, DateTimeKind.Utc);
    private static DateTime Micros(DateTime utc) => new(utc.Ticks - utc.Ticks % 10, DateTimeKind.Utc);

    public async Task<List<EmprestimoDto>> ListarAsync(int? clienteId = null,
        int? produtoId = null, bool incluirEncerrados = false, int? id = null)
    {
        var consulta = banco.EmprestimosGarrafao.AsNoTracking();
        if (!incluirEncerrados) consulta = consulta.Where(e => e.Saldo > 0);
        if (id.HasValue) consulta = consulta.Where(e => e.Id == id.Value);
        if (clienteId.HasValue) consulta = consulta.Where(e => e.ClienteId == clienteId.Value);
        if (produtoId.HasValue) consulta = consulta.Where(e => e.ProdutoId == produtoId.Value);
        var dados = await consulta.Include(e => e.Cliente).Include(e => e.Produto)
            .Include(e => e.Devolucoes).AsSingleQuery()
            .OrderBy(e => e.DataEmprestimo == null).ThenBy(e => e.DataEmprestimo)
            .ThenBy(e => e.Id).ToListAsync();
        var hoje = Local(DateTime.UtcNow);
        return dados.Select(e =>
        {
            DateOnly? dia = e.DataEmprestimo is DateTime data ? Local(data) : null;
            return new EmprestimoDto(e.Id, e.IdSincronizacao, e.ClienteId,
                e.Cliente.Nome, e.Cliente.Telefone, e.ProdutoId, e.Produto.Nome, e.VendaId,
                dia, dia.HasValue && e.Saldo > 0 ? Math.Max(0, hoje.DayNumber - dia.Value.DayNumber) : null,
                e.Quantidade, e.Saldo, e.RegistradoPor,
                e.Devolucoes.OrderBy(d => d.DataDevolucao).ThenBy(d => d.Id)
                    .Select(d => new HistoricoDevolucaoDto(d.Id, d.IdSincronizacao,
                        d.Quantidade, Utc(d.DataDevolucao), d.RegistradoPor)).ToList());
        }).ToList();
    }

    private static ResultadoEmprestimo Conflito() =>
        new(409, Erro: "Identificador já utilizado com dados diferentes.");

    public async Task<ResultadoEmprestimo> AnotarAsync(AnotacaoDto dto)
    {
        if (dto.IdSincronizacao == Guid.Empty || dto.ClienteId <= 0 || dto.ProdutoId <= 0 ||
            dto.Quantidade <= 0 || dto.DataEmprestimo > Local(DateTime.UtcNow) ||
            dto.DataEmprestimo < new DateOnly(1000, 1, 1))
            return new(400, Erro: "Confira a chave, cliente, produto, quantidade e data da anotação.");

        DateTime? data = dto.DataEmprestimo?.ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc);
        async Task<ResultadoEmprestimo?> Reenvio()
        {
            var e = await banco.EmprestimosGarrafao.AsNoTracking()
                .SingleOrDefaultAsync(x => x.IdSincronizacao == dto.IdSincronizacao);
            if (e == null) return null;
            return e.VendaId == null && e.ClienteId == dto.ClienteId && e.ProdutoId == dto.ProdutoId &&
                e.Quantidade == dto.Quantidade && e.DataEmprestimo == data
                ? new ResultadoEmprestimo(200, e.Id) : Conflito();
        }
        var anterior = await Reenvio();
        if (anterior != null) return anterior;
        if (!await banco.Clientes.AnyAsync(c => c.Id == dto.ClienteId && c.Ativo) ||
            !await banco.Produtos.AnyAsync(p => p.Id == dto.ProdutoId && p.Ativo))
            return new(400, Erro: "Cliente ou produto inexistente ou inativo.");

        var novo = new EmprestimoGarrafao(dto.IdSincronizacao, dto.ClienteId,
            dto.ProdutoId, dto.Quantidade, data);
        banco.EmprestimosGarrafao.Add(novo);
        try
        {
            await banco.SaveChangesAsync();
            return new(201, novo.Id);
        }
        catch (DbUpdateException)
        {
            banco.ChangeTracker.Clear();
            var repetido = await Reenvio();
            if (repetido != null) return repetido;
            throw;
        }
    }

    public async Task<ResultadoEmprestimo> DevolverAsync(int id, DevolverDto dto, int? saldoEsperado = null)
    {
        var agora = DateTime.UtcNow;
        var instante = Micros(dto.DataDevolucao?.UtcDateTime ?? agora);
        if (id <= 0 || dto.IdSincronizacao == Guid.Empty || dto.ProdutoId <= 0 ||
            dto.Quantidade <= 0 || instante.Year < 1000 || instante > agora)
            return new(400, Erro: "Confira a chave, produto, quantidade e data da devolução.");

        async Task<ResultadoEmprestimo?> Reenvio()
        {
            var d = await banco.DevolucoesGarrafao.AsNoTracking().Include(x => x.Emprestimo)
                .SingleOrDefaultAsync(x => x.IdSincronizacao == dto.IdSincronizacao);
            if (d == null) return null;
            return d.EmprestimoId == id && d.Emprestimo.ProdutoId == dto.ProdutoId &&
                d.Quantidade == dto.Quantidade &&
                (!dto.DataDevolucao.HasValue || instante == d.DataDevolucao)
                ? new ResultadoEmprestimo(200, id) : Conflito();
        }

        var anterior = await Reenvio();
        if (anterior != null) return anterior;
        var e = await banco.EmprestimosGarrafao.SingleOrDefaultAsync(x => x.Id == id);
        if (e == null) return new(404, Erro: "Empréstimo não encontrado.");
        if (e.ProdutoId != dto.ProdutoId)
            return new(400, Erro: "O garrafão deve ser da mesma marca do empréstimo.");
        // Primeiro reconheça o reenvio, mesmo que o saldo já tenha mudado.
        if (saldoEsperado.HasValue && saldoEsperado.Value != e.Saldo)
            return await Reenvio() ?? new ResultadoEmprestimo(409,
                Erro: "Saldo diferente do registrado no aparelho. Atualize e confira antes de confirmar.");
        if (dto.Quantidade > e.Saldo)
            return await Reenvio() ?? new ResultadoEmprestimo(409, Erro: "Quantidade acima do saldo pendente.");
        if (instante < e.DataEmprestimo)
            return new(400, Erro: "A devolução antecede o empréstimo.");

        e.Devolver(dto.IdSincronizacao, dto.ProdutoId, dto.Quantidade, instante);
        try
        {
            // Um único SaveChanges mantém a baixa e seu histórico na mesma transação.
            await banco.SaveChangesAsync();
            return new(201, id);
        }
        catch (DbUpdateException ex)
        {
            banco.ChangeTracker.Clear();
            var repetido = await Reenvio();
            if (repetido != null) return repetido;
            if (ex is DbUpdateConcurrencyException)
                return new(409, Erro: "Saldo alterado em outro aparelho. Atualize a lista.");
            throw;
        }
    }
}
