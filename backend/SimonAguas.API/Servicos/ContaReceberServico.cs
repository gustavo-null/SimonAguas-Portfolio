using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.ContasReceber;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos;

public class ContaReceberServico
{
    private readonly SimonAguasContexto _contexto;

    public ContaReceberServico(SimonAguasContexto contexto)
    {
        _contexto = contexto;
    }

    // Consulta base das contas a receber
    private IQueryable<ContaReceber> ConsultarContas()
    {
        return _contexto.ContasReceber
            .AsNoTracking()
            .Include(c => c.Venda)
                .ThenInclude(v => v.Cliente)
            .Include(c => c.Venda)
                .ThenInclude(v => v.Pagamentos);
    }

    // Listagem das contas em aberto
    public async Task<List<ContaReceberDto>> ListarAsync(
        int? clienteId = null,
        TipoPendencia? tipoPendencia = null)
    {
        var consulta = ConsultarContas();

        if (clienteId.HasValue)
        {
            consulta = consulta.Where(c =>
                c.Venda.ClienteId == clienteId.Value);
        }

        if (tipoPendencia.HasValue)
        {
            consulta = consulta.Where(c =>
                c.TipoPendencia == tipoPendencia.Value);
        }

        var contas = await consulta
            .Where(c =>
                c.Venda.ValorTotal >
                (c.Venda.Pagamentos.Sum(p => (decimal?)p.Valor) ?? 0m))
            .OrderBy(c => c.DataVencimento == null)
            .ThenBy(c => c.DataVencimento)
            .ThenBy(c => c.Venda.DataVenda)
            .ToListAsync();

        return contas.Select(ConverterParaDto).ToList();
    }

    // Busca de uma conta pelo ID
    public async Task<ContaReceberDto?> BuscarPorIdAsync(int id)
    {
        var conta = await ConsultarContas()
            .FirstOrDefaultAsync(c => c.Id == id);

        if (conta == null)
            return null;

        return ConverterParaDto(conta);
    }

    // Registro de pagamento
    public async Task<(Pagamento? Pagamento, string? Erro, bool JaExistia)>
        RegistrarPagamentoAsync(int vendaId, RegistrarPagamentoDto dto)
    {
        if (dto.IdSincronizacao == Guid.Empty)
        {
            return (null,
                "Identificador de sincronização inválido.", false);
        }

        if (!Enum.IsDefined(dto.FormaPagamento))
            return (null, "Forma de pagamento inválida.", false);

        if (dto.Valor <= 0 ||
            dto.Valor != decimal.Round(dto.Valor, 2))
        {
            return (null, "Valor de pagamento inválido.", false);
        }

        var idSincronizacao = dto.IdSincronizacao ?? Guid.NewGuid();

        try
        {
            await using var transacao = await _contexto.Database
                .BeginTransactionAsync(
                    System.Data.IsolationLevel.ReadCommitted);

            // Bloqueia a venda durante a quitação
            var vendas = await _contexto.Vendas
                .FromSqlInterpolated(
                    $"SELECT * FROM `Vendas` WHERE `Id` = {vendaId} FOR UPDATE")
                .AsNoTracking()
                .ToListAsync();

            if (vendas.Count == 0)
                return (null, "Venda não encontrada.", false);

            // Verificação de pagamento duplicado
            var existente = await BuscarPorSincronizacaoAsync(
                idSincronizacao);

            if (existente != null)
            {
                if (existente.VendaId != vendaId ||
                    existente.Valor != dto.Valor ||
                    existente.FormaPagamento != dto.FormaPagamento ||
                    DataOperacao.Diverge(existente.DataPagamento, dto.DataPagamento))
                {
                    return (null,
                        "Identificador utilizado em outro pagamento.",
                        false);
                }

                return (existente, null, true);
            }

            // Busca da conta a receber
            var conta = await ConsultarContas()
                .FirstOrDefaultAsync(c => c.VendaId == vendaId);

            if (conta == null)
            {
                return (null,
                    "Esta venda não possui conta a receber.", false);
            }

            // Cálculo do saldo pendente
            decimal valorRecebido = conta.Venda.Pagamentos
                .Sum(p => p.Valor);

            decimal saldoPendente =
                conta.Venda.ValorTotal - valorRecebido;

            if (saldoPendente <= 0)
                return (null, "Esta dívida já foi quitada.", false);

            // Bloqueio de pagamentos parciais
            if (dto.Valor < saldoPendente)
            {
                return (null,
                    "Não são permitidos pagamentos parciais.", false);
            }

            if (dto.Valor > saldoPendente)
            {
                return (null,
                    "O valor informado é superior à dívida.", false);
            }

            var dataPagamento = DataOperacao.Normalizar(dto.DataPagamento);

            if (dataPagamento < conta.Venda.DataVenda)
            {
                return (null,
                    "O pagamento não pode ser anterior à venda.", false);
            }

            // Criação do pagamento
            var pagamento = new Pagamento
            {
                IdSincronizacao = idSincronizacao,
                VendaId = vendaId,
                Valor = dto.Valor,
                FormaPagamento = dto.FormaPagamento,
                DataPagamento = dataPagamento
            };

            _contexto.Pagamentos.Add(pagamento);

            await _contexto.SaveChangesAsync();
            await transacao.CommitAsync();

            return (pagamento, null, false);
        }
        catch (DbUpdateException)
        {
            var existente = await BuscarPorSincronizacaoAsync(
                idSincronizacao);

            if (existente != null)
            {
                if (existente.VendaId != vendaId ||
                    existente.Valor != dto.Valor ||
                    existente.FormaPagamento != dto.FormaPagamento ||
                    DataOperacao.Diverge(existente.DataPagamento, dto.DataPagamento))
                {
                    return (null,
                        "Identificador utilizado em outro pagamento.",
                        false);
                }

                return (existente, null, true);
            }

            throw;
        }
    }

    // Busca pelo identificador de sincronização
    private async Task<Pagamento?> BuscarPorSincronizacaoAsync(Guid id)
    {
        return await _contexto.Pagamentos
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.IdSincronizacao == id);
    }

    // Conversão da conta para DTO
    private static ContaReceberDto ConverterParaDto(ContaReceber conta)
    {
        decimal valorRecebido = conta.Venda.Pagamentos
            .Sum(p => p.Valor);

        decimal saldoPendente =
            conta.Venda.ValorTotal - valorRecebido;

        // Horário local de Fortaleza
        var fusoHorario = TimeZoneInfo.FindSystemTimeZoneById(
            "America/Fortaleza");

        var hoje = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.UtcNow, fusoHorario).Date;

        bool vencida =
            saldoPendente > 0 &&
            conta.DataVencimento.HasValue &&
            conta.DataVencimento.Value.Date < hoje;

        return new ContaReceberDto
        {
            Id = conta.Id,
            IdSincronizacao = conta.IdSincronizacao,
            VendaId = conta.VendaId,
            ClienteId = conta.Venda.ClienteId,
            NomeCliente = conta.Venda.Cliente.Nome,
            Telefone = conta.Venda.Cliente.Telefone,

            DataVenda = DateTime.SpecifyKind(
                conta.Venda.DataVenda, DateTimeKind.Utc),

            DataVencimento = conta.DataVencimento,
            TipoPendencia = conta.TipoPendencia.ToString(),
            ValorTotal = conta.Venda.ValorTotal,
            ValorRecebido = valorRecebido,
            SaldoPendente = saldoPendente,
            Vencida = vencida
        };
    }
}
