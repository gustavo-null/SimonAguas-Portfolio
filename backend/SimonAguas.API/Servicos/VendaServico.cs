using Microsoft.EntityFrameworkCore;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.DTOs.Assistente;
using SimonAguas.API.Modelos;

namespace SimonAguas.API.Servicos;

public class VendaServico
{
    private readonly SimonAguasContexto _contexto;

    public VendaServico(SimonAguasContexto contexto)
    {
        _contexto = contexto;
    }

    // Preparação dos itens e cálculo do valor total
    public async Task<(List<ItemVenda> Itens, decimal ValorTotal, string? Erro)>
        PrepararItensAsync(List<CriarItemVendaDto> itensDto)
    {
        const decimal valorMaximo = 9999999999.99m;

        if (itensDto == null || itensDto.Count == 0)
            return ([], 0m, "Informe pelo menos um produto.");

        if (itensDto.Any(i => i == null))
            return ([], 0m, "Item de venda inválido.");

        var ids = itensDto
            .Select(i => i.ProdutoId)
            .Distinct()
            .ToList();

        var produtos = await _contexto.Produtos
            .Where(p => p.Ativo && ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);

        var itens = new List<ItemVenda>();
        decimal valorTotal = 0m;

        foreach (var dto in itensDto)
        {
            if (!produtos.TryGetValue(dto.ProdutoId, out var produto))
                return ([], 0m, "Produto não encontrado ou inativo.");

            if (dto.Quantidade <= 0)
                return ([], 0m, "Quantidade inválida.");

            if (!Enum.IsDefined(dto.Modalidade))
                return ([], 0m, "Modalidade de venda inválida.");

            bool transferencia = dto.Modalidade == ModalidadeVenda.Transferencia;
            if (!transferencia && (dto.AvisoRegistrado.HasValue || dto.RecusouCompra.HasValue))
                return ([], 0m, "Aviso e recusa são campos exclusivos da transferência.");
            decimal adicional = transferencia ? produto.AdicionalTransferencia : 0m;
            if (transferencia && (adicional <= 0 || adicional != decimal.Round(adicional, 2)))
                return ([], 0m, "Adicional de transferência inválido.");

            bool exigePrecoNegociado =
                dto.Modalidade == ModalidadeVenda.GarrafaoCompleto &&
                produto.PrecoCompleto == null;

            if (!exigePrecoNegociado && dto.PrecoNegociado.HasValue)
                return ([], 0m, "Este produto possui preço fixo.");

            decimal? preco = dto.Modalidade switch
            {
                ModalidadeVenda.Troca => produto.PrecoTroca,
                ModalidadeVenda.Transferencia => produto.PrecoTroca + adicional,

                ModalidadeVenda.GarrafaoCompleto =>
                    produto.PrecoCompleto ?? dto.PrecoNegociado,

                _ => null
            };

            if (preco == null || preco <= 0 ||
                preco > valorMaximo ||
                preco.Value != decimal.Round(preco.Value, 2))
            {
                return ([], 0m,
                    $"Informe um preço válido para {produto.Nome}.");
            }

            // Uma venda offline nunca deve ser recalculada silenciosamente.
            if (dto.PrecoUnitarioEsperado.HasValue && dto.PrecoUnitarioEsperado != preco)
                return ([], 0m, "O preço mudou. Confira a venda antes de sincronizar.");

            valorTotal += preco.Value * dto.Quantidade;

            if (valorTotal > valorMaximo)
                return ([], 0m, "Valor total acima do limite permitido.");

            itens.Add(new ItemVenda
            {
                IdSincronizacao = Guid.NewGuid(),
                ProdutoId = produto.Id,
                Produto = produto,
                Modalidade = dto.Modalidade,
                Quantidade = dto.Quantidade,
                AdicionalUnitario = adicional,
                AvisoRegistrado = dto.AvisoRegistrado,
                RecusouCompra = dto.RecusouCompra,
                PrecoUnitario = preco.Value
            });
        }

        if (itens.Sum(i => (long)i.Quantidade) > int.MaxValue)
            return ([], 0m, "Quantidade total acima do limite permitido.");

        return (itens, valorTotal, null);
    }

    // Cada produto tem sua própria fila. A leitura acontece dentro da
    // mesma transação serializável que registra a venda e as saídas.
    private async Task<FilaPeps> MontarFilaAsync(int produtoId, DateTime dataVenda)
    {
        var movimentos = _contexto.MovimentacoesEstoque
            .AsNoTracking()
            .Where(m => m.ProdutoId == produtoId);

        var entradas = await movimentos
            .Where(m => m.Tipo == TipoMovimentacao.Entrada)
            .Select(m => new FilaPeps.Entrada(
                m.Id, m.DataMovimentacao, m.Quantidade, m.CustoUnitario))
            .ToListAsync();

        // Algumas saídas antigas só possuem custo no item da venda.
        var saidas = await movimentos
            .Where(m => m.Tipo == TipoMovimentacao.Saida)
            .GroupBy(m => m.CustoUnitario ?? m.ItemVenda!.CustoUnitario)
            .Select(g => new
            {
                Custo = g.Key,
                Quantidade = g.Sum(m => (long)m.Quantidade)
            })
            .ToListAsync();

        return new FilaPeps(entradas,
            saidas.Select(s => (s.Custo, s.Quantidade)), dataVenda);
    }

    private async Task<List<ItemVenda>> AplicarCustosAsync(
        List<ItemVenda> itens, DateTime dataVenda)
    {
        var filas = new Dictionary<int, FilaPeps>();
        var resultado = new List<ItemVenda>();

        foreach (var item in itens)
        {
            // Regra ilustrativa do catálogo fictício: Demoágua tem custo zero de demonstração.
            if (item.Produto.Nome == "Demoágua" || !item.Produto.ControlaEstoque)
            {
                item.CustoUnitario = item.Produto.Nome == "Demoágua" ? 0m : null;
                resultado.Add(item);
                continue;
            }

            if (!filas.TryGetValue(item.ProdutoId, out var fila))
            {
                fila = await MontarFilaAsync(item.ProdutoId, dataVenda);
                filas.Add(item.ProdutoId, fila);
            }

            // Cada faixa recebe seu custo exato em centavos. Por exemplo,
            // 2 x 11 + 1 x 13 = 35, sem arredondar uma média por unidade.
            foreach (var parte in fila.Retirar(item.Quantidade))
            {
                resultado.Add(new ItemVenda
                {
                    IdSincronizacao = Guid.NewGuid(),
                    ProdutoId = item.ProdutoId,
                    Produto = item.Produto,
                    Modalidade = item.Modalidade,
                    Quantidade = parte.Quantidade,
                    PrecoUnitario = item.PrecoUnitario,
                    AdicionalUnitario = item.AdicionalUnitario,
                    AvisoRegistrado = item.AvisoRegistrado,
                    RecusouCompra = item.RecusouCompra,
                    CustoUnitario = parte.Custo
                });
            }
        }

        return resultado;
    }

    // Comparar com o registro original, mesmo se ele já foi quitado
    // ou o cadastro do produto mudou depois da venda.
    private async Task<(Venda? Venda, string? Erro, bool JaExistia)>
        ConferirReenvioAsync(Venda venda, CriarVendaDto dto)
    {
        const string conflito = "O identificador já foi usado em uma venda com dados diferentes.";
        var conta = venda.ContaReceber;
        FormaPagamento? pagamentoOriginal = conta == null
            ? venda.Pagamentos.OrderBy(p => p.Id).FirstOrDefault()?.FormaPagamento
            : null;

        if (venda.ClienteId != dto.ClienteId ||
            venda.Entrega != dto.Entrega ||
            venda.VaziosDevolvidos != dto.VaziosDevolvidos ||
            conta?.TipoPendencia != dto.TipoPendencia ||
            pagamentoOriginal != dto.FormaPagamento ||
            (conta != null && conta.DataVencimento != dto.DataVencimento?.ToDateTime(TimeOnly.MinValue)) ||
            (dto.DataVenda.HasValue && venda.DataVenda.Ticks / 10 != dto.DataVenda.Value.UtcDateTime.Ticks / 10) ||
            dto.Itens == null || dto.Itens.Count == 0)
            return (null, conflito, false);

        // O PEPS pode dividir um item em várias linhas de custo.
        var saldo = venda.Itens
            .GroupBy(i => (i.ProdutoId, i.Modalidade, i.PrecoUnitario, i.AvisoRegistrado, i.RecusouCompra))
            .ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Quantidade));

        foreach (var item in dto.Itens)
        {
            if (item == null || item.Quantidade <= 0 ||
                (item.PrecoNegociado.HasValue && item.PrecoUnitarioEsperado.HasValue &&
                 item.PrecoNegociado != item.PrecoUnitarioEsperado))
                return (null, conflito, false);

            var preco = item.PrecoUnitarioEsperado ?? item.PrecoNegociado;
            if (!preco.HasValue)
            {
                // Compatibilidade com o cadastro online sem preço esperado.
                var precos = saldo.Keys
                    .Where(k => k.ProdutoId == item.ProdutoId && k.Modalidade == item.Modalidade)
                    .Select(k => k.PrecoUnitario).Take(2).ToArray();
                if (precos.Length != 1)
                    return (null, conflito, false);
                preco = precos[0];
            }

            var chave = (item.ProdutoId, item.Modalidade, preco.Value, item.AvisoRegistrado, item.RecusouCompra);
            if (!saldo.TryGetValue(chave, out var quantidade) || item.Quantidade > quantidade)
                return (null, conflito, false);

            saldo[chave] -= item.Quantidade;
        }

        if (saldo.Values.Any(q => q != 0))
            return (null, conflito, false);

        // Uma devolução posterior altera apenas o saldo. A operação original é imutável.
        var originais = await _contexto.EmprestimosGarrafao.AsNoTracking()
            .Where(e => e.VendaId == venda.Id)
            .Select(e => new { e.ProdutoId, e.Quantidade }).ToListAsync();
        if (originais.Count != 0 || dto.VaziosPorProduto != null)
        {
            var calculo = EmprestimosDaVenda.Calcular(dto);
            if (calculo.Erro != null || calculo.Pendentes.Count != originais.Count ||
                originais.Any(e => calculo.Pendentes.GetValueOrDefault(e.ProdutoId) != e.Quantidade))
                return (null, conflito, false);
        }
        // Reenvios antigos não geram empréstimos retroativos.
        return (venda, null, true);
    }

    private static bool Impasse(Exception erro)
    {
        for (Exception? atual = erro; atual != null; atual = atual.InnerException)
            if (atual is MySql.Data.MySqlClient.MySqlException { Number: 1213 }) return true;
        return false;
    }

    // Registro da venda
    public Task<(Venda? Venda, string? Erro, bool JaExistia)>
        RegistrarAsync(CriarVendaDto dto) => RegistrarAsync(dto, null);

    // A confirmação do assistente é interna; a API pública mantém o contrato anterior.
    internal async Task<(Venda? Venda, string? Erro, bool JaExistia)>
        RegistrarAsync(CriarVendaDto dto, ClienteConfirmadoDto? confirmado)
    {
        if (dto.IdSincronizacao == Guid.Empty)
            return (null, "Identificador de sincronização inválido.", false);

        var idSincronizacao = dto.IdSincronizacao ?? Guid.NewGuid();

        // Em um impasse, o MySQL desfaz a transação vítima. Repita a operação
        // inteira com a mesma chave e leituras novas, inclusive a fila PEPS.
        for (var tentativa = 0; ; tentativa++)
        {
            try
            {
                return await GravarVendaAsync(dto, idSincronizacao, confirmado);
            }
            catch (Exception erro) when (Impasse(erro))
            {
                _contexto.ChangeTracker.Clear();
                if (tentativa >= 2)
                    return (null, "Venda concorrente. Reenvie com o mesmo identificador.", false);
                await Task.Delay(Random.Shared.Next(25, 80) * (tentativa + 1));
            }
        }
    }

    private async Task<(Venda? Venda, string? Erro, bool JaExistia)>
        GravarVendaAsync(CriarVendaDto dto, Guid idSincronizacao, ClienteConfirmadoDto? confirmado)
    {
        try
        {
            await using var transacao = await _contexto.Database
                .BeginTransactionAsync(
                    System.Data.IsolationLevel.Serializable);

            // Verificação de venda duplicada
            var existente = await BuscarPorSincronizacaoAsync(
                idSincronizacao);

            if (existente != null)
                return await ConferirReenvioAsync(existente, dto);

            // Validação do cliente
            var cliente = await _contexto.Clientes
                .FirstOrDefaultAsync(c =>
                    c.Id == dto.ClienteId && c.Ativo);

            if (cliente == null)
                return (null, "Cliente não encontrado ou inativo.", false);

            if (confirmado is not null &&
                (cliente.Id != confirmado.Id || cliente.Nome != confirmado.Nome ||
                 (dto.Entrega && (string.IsNullOrWhiteSpace(cliente.Endereco) ||
                  !string.Equals(cliente.Endereco.Trim(), confirmado.Endereco?.Trim(), StringComparison.Ordinal) ||
                  !string.Equals(cliente.PontoReferencia?.Trim(), confirmado.PontoReferencia?.Trim(), StringComparison.Ordinal)))))
                return (null, "O cadastro mudou. Confirme novamente o cliente e o endereço.", false);

            // Validação dos vasilhames
            if (dto.VaziosDevolvidos < 0)
                return (null, "Quantidade de vazios inválida.", false);

            // Validação do pagamento
            if (dto.FormaPagamento.HasValue ==
                dto.TipoPendencia.HasValue)
            {
                return (null,
                    "Informe um pagamento ou uma pendência.", false);
            }

            if (dto.FormaPagamento.HasValue &&
                !Enum.IsDefined(dto.FormaPagamento.Value))
            {
                return (null, "Forma de pagamento inválida.", false);
            }

            if (dto.TipoPendencia.HasValue &&
                !Enum.IsDefined(dto.TipoPendencia.Value))
            {
                return (null, "Tipo de pendência inválido.", false);
            }

            // Validação do fiado
            if (dto.TipoPendencia == TipoPendencia.Fiado)
            {
                if (!dto.DataVencimento.HasValue)
                {
                    return (null,
                        "Informe a data combinada para pagamento.", false);
                }

                var possuiFiado = await _contexto.Vendas
                    .AnyAsync(v =>
                        v.ClienteId == dto.ClienteId &&
                        v.ContaReceber != null &&
                        v.ContaReceber.TipoPendencia ==
                            TipoPendencia.Fiado &&
                        v.ValorTotal >
                            (v.Pagamentos.Sum(p => (decimal?)p.Valor) ?? 0m));

                if (possuiFiado)
                {
                    return (null,
                        "O cliente possui fiado em aberto.", false);
                }
            }

            // Preparação dos produtos
            var resultado = await PrepararItensAsync(dto.Itens);

            if (resultado.Erro != null)
                return (null, resultado.Erro, false);

            var emprestimos = EmprestimosDaVenda.Calcular(dto);
            if (emprestimos.Erro != null)
                return (null, emprestimos.Erro, false);

            var dataVenda = DataOperacao.Normalizar(dto.DataVenda);

            var itensComCusto = await AplicarCustosAsync(resultado.Itens, dataVenda);

            // Criação da venda
            var venda = new Venda
            {
                IdSincronizacao = idSincronizacao,
                ClienteId = cliente.Id,
                Cliente = cliente,
                DataVenda = dataVenda,
                Entrega = dto.Entrega,
                EntregaAcompanhada = dto.Entrega,
                VaziosDevolvidos = dto.VaziosDevolvidos,
                ValorTotal = resultado.ValorTotal,
                Itens = itensComCusto
            };

            // Venda paga na hora
            if (dto.FormaPagamento.HasValue)
            {
                venda.Pagamentos.Add(new Pagamento
                {
                    IdSincronizacao = Guid.NewGuid(),
                    Valor = venda.ValorTotal,
                    FormaPagamento = dto.FormaPagamento.Value,
                    DataPagamento = dataVenda
                });
            }

            // Fiado ou Pix pendente
            if (dto.TipoPendencia.HasValue)
            {
                venda.ContaReceber = new ContaReceber
                {
                    IdSincronizacao = Guid.NewGuid(),
                    TipoPendencia = dto.TipoPendencia.Value,
                    DataVencimento = dto.DataVencimento?
                        .ToDateTime(TimeOnly.MinValue)
                };
            }

            _contexto.Vendas.Add(venda);

            foreach (var (produtoId, quantidade) in emprestimos.Pendentes)
            {
                _contexto.EmprestimosGarrafao.Add(new EmprestimoGarrafao(
                    Guid.NewGuid(), cliente.Id, produtoId, quantidade, dataVenda, venda));
            }

            // Registro das saídas de estoque
            foreach (var item in venda.Itens)
            {
                if (item.Produto.ControlaEstoque)
                {
                    _contexto.MovimentacoesEstoque.Add(
                        new MovimentacaoEstoque
                        {
                            IdSincronizacao = Guid.NewGuid(),
                            ProdutoId = item.ProdutoId,
                            ItemVenda = item,
                            Tipo = TipoMovimentacao.Saida,
                            Quantidade = item.Quantidade,
                            CustoUnitario = item.CustoUnitario,
                            DataMovimentacao = dataVenda
                        });
                }
            }

            // Salvamento das alterações
            await _contexto.SaveChangesAsync();
            await transacao.CommitAsync();

            return (venda, null, false);
        }
        catch (DbUpdateException ex) when (!Impasse(ex))
        {
            var existente = await BuscarPorSincronizacaoAsync(
                idSincronizacao);

            if (existente != null)
                return await ConferirReenvioAsync(existente, dto);

            throw;
        }
    }

    // Consulta base das vendas
    private IQueryable<Venda> ConsultarVendas()
    {
        return _contexto.Vendas
            .AsNoTracking()
            .AsSplitQuery()
            .Include(v => v.Cliente)
            .Include(v => v.Itens)
                .ThenInclude(i => i.Produto)
            .Include(v => v.Pagamentos)
            .Include(v => v.ContaReceber);
    }

    // Busca pelo identificador de sincronização
    private async Task<Venda?> BuscarPorSincronizacaoAsync(Guid id)
    {
        return await ConsultarVendas()
            .FirstOrDefaultAsync(v => v.IdSincronizacao == id);
    }

    // Listagem de vendas e histórico por cliente
    public async Task<List<VendaDto>> ListarAsync(
        int? clienteId = null)
    {
        var consulta = ConsultarVendas();

        if (clienteId.HasValue)
        {
            consulta = consulta.Where(v =>
                v.ClienteId == clienteId.Value);
        }

        var vendas = await consulta
            .OrderByDescending(v => v.DataVenda)
            .ThenByDescending(v => v.Id)
            .ToListAsync();

        return vendas.Select(ConverterParaDto).ToList();
    }

    // Busca de venda pelo ID
    public async Task<VendaDto?> BuscarPorIdAsync(int id)
    {
        var venda = await ConsultarVendas()
            .FirstOrDefaultAsync(v => v.Id == id);

        if (venda == null)
            return null;

        return ConverterParaDto(venda);
    }

    // Conversão da venda para DTO
    public static VendaDto ConverterParaDto(Venda venda)
    {
        decimal valorRecebido = venda.Pagamentos
            .Sum(p => p.Valor);

        decimal saldoPendente =
            venda.ValorTotal - valorRecebido;

        var ultimoPagamento = venda.Pagamentos
            .OrderByDescending(p => p.DataPagamento)
            .ThenByDescending(p => p.Id)
            .FirstOrDefault();

        string situacao;

        if (saldoPendente <= 0)
            situacao = "Pago";
        else if (venda.ContaReceber?.TipoPendencia ==
                 TipoPendencia.Fiado)
            situacao = "Fiado";
        else if (venda.ContaReceber?.TipoPendencia ==
                 TipoPendencia.PixPendente)
            situacao = "Pix pendente";
        else
            situacao = "Pendente";

        return new VendaDto
        {
            Id = venda.Id,
            RegistradoPor = venda.RegistradoPor,
            PagamentoRegistradoPor = ultimoPagamento?.RegistradoPor,
            IdSincronizacao = venda.IdSincronizacao,
            ClienteId = venda.ClienteId,
            NomeCliente = venda.Cliente.Nome,

            DataVenda = DateTime.SpecifyKind(
                venda.DataVenda, DateTimeKind.Utc),

            Entrega = venda.Entrega,
            EntregaAcompanhada = venda.EntregaAcompanhada,
            DataEntrega = venda.DataEntrega.HasValue
                ? DateTime.SpecifyKind(venda.DataEntrega.Value, DateTimeKind.Utc)
                : null,
            EntreguePor = venda.EntreguePor,
            VaziosDevolvidos = venda.VaziosDevolvidos,
            ValorTotal = venda.ValorTotal,
            ValorRecebido = valorRecebido,
            SaldoPendente = saldoPendente,

            FormaPagamento = ultimoPagamento?.FormaPagamento.ToString(),

            // A quitação pode ocorrer em outro dia, como no fiado e no Pix pendente.
            DataPagamento = saldoPendente <= 0 && ultimoPagamento != null
                ? DateTime.SpecifyKind(ultimoPagamento.DataPagamento, DateTimeKind.Utc)
                : null,

            TipoPendencia = saldoPendente > 0
                ? venda.ContaReceber?.TipoPendencia.ToString()
                : null,

            DataVencimento = venda.ContaReceber?.DataVencimento,
            Situacao = situacao,

            // No histórico, juntar as faixas com o mesmo preço e modalidade.
            Itens = venda.Itens
                .GroupBy(i => new { i.ProdutoId, i.Modalidade, i.PrecoUnitario, i.AdicionalUnitario, i.AvisoRegistrado, i.RecusouCompra })
                .Select(g => new ItemVendaDto
                {
                    ProdutoId = g.Key.ProdutoId,
                    NomeProduto = g.First().Produto.Nome,
                    Modalidade = g.Key.Modalidade.ToString(),
                    Quantidade = g.Sum(i => i.Quantidade),
                    PrecoUnitario = g.Key.PrecoUnitario,
                    AdicionalUnitario = g.Key.AdicionalUnitario,
                    AvisoRegistrado = g.Key.AvisoRegistrado,
                    RecusouCompra = g.Key.RecusouCompra,
                    Subtotal = g.Sum(i => i.Quantidade * i.PrecoUnitario)
                }).ToList()
        };
    }
}
