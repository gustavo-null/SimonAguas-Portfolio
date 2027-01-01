using Microsoft.AspNetCore.Mvc;
using SimonAguas.API.Controllers;
using SimonAguas.API.DTOs.ContasReceber;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;
using SimonAguas.API.Dados;
using SimonAguas.API.DTOs.Estoque;
using SimonAguas.API.DTOs.Vendas;
using SimonAguas.API.Modelos;
using SimonAguas.API.Servicos;

// Teste de integração dos serviços, sem iniciar o servidor HTTP.
// Só aceita MySQL local. Nenhum comando recebe o nome do banco da API.
try
{
    await ExecutarAsync();
    Console.WriteLine("PEPS, sincronização e empréstimos com MySQL aprovados.");
    return 0;
}
catch (Exception erro)
{
    if (erro.GetBaseException() is MySqlException mysql)
    {
        Console.Error.WriteLine($"Falha no MySQL local (código {mysql.Number}).");
        Console.Error.WriteLine(mysql.Number switch
        {
            1044 or 1142 => "Confira as permissões para criar e remover o banco de teste.",
            1045 => "Verifique a configuração local de acesso ao MySQL.",
            1042 or 2003 => "Confira se o MySQL local está ligado.",
            _ => mysql.Message
        });
    }
    else
    {
        Console.Error.WriteLine($"Falha - {erro.Message}");
    }
    return 1;
}

static async Task ExecutarAsync()
{
    var pastaApi = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "SimonAguas.API"));
    var config = new ConfigurationBuilder()
        .SetBasePath(pastaApi)
        .AddJsonFile("appsettings.json", optional: true)
        .AddJsonFile("appsettings.Development.json", optional: true)
        .AddUserSecrets<SimonAguasContexto>(optional: true)
        .AddEnvironmentVariables()
        .Build();

    var origem = config.GetConnectionString("ConexaoPadrao");
    if (string.IsNullOrWhiteSpace(origem))
        throw new InvalidOperationException("ConexaoPadrao não encontrada na configuração local da API.");

    var conexao = new MySqlConnectionStringBuilder(origem);
    var servidor = conexao.Server.Trim().ToLowerInvariant();
    if (servidor is not ("localhost" or "127.0.0.1" or "::1") || conexao.Database != "simon_aguas_portfolio" || conexao.Port != 3306)
        throw new InvalidOperationException("Teste cancelado. Use apenas o MySQL local.");

    // Nunca abrir a conexão original. O nome do banco é gerado aqui,
    // sem argumentos do terminal e sem aceitar esquemas preexistentes.
    var nome = "simon_peps_teste_" + Guid.NewGuid().ToString("N");
    conexao.Database = "";
    conexao.Pooling = false;
    await using var servidorLocal = new MySqlConnection(conexao.ConnectionString);
    await servidorLocal.OpenAsync();

    async Task ExecutarDdlAsync(string sql)
    {
        using var comando = new MySqlCommand(sql, servidorLocal);
        await comando.ExecuteNonQueryAsync();
    }

    // Se CREATE falhar, não entrar no bloco de limpeza.
    await ExecutarDdlAsync($"CREATE DATABASE `{nome}` CHARACTER SET utf8mb4");
    try
    {
        Console.WriteLine($"Banco isolado criado - {nome}");
        conexao.Database = nome;
        var builder = new DbContextOptionsBuilder<SimonAguasContexto>();
        builder.UseMySQL(conexao.ConnectionString);
        var opcoes = builder.Options;

        await using (var inicio = new SimonAguasContexto(opcoes))
        {
            await inicio.Database.OpenConnectionAsync();
            await using var verificar = inicio.Database.GetDbConnection().CreateCommand();
            verificar.CommandText = "SELECT DATABASE()";
            if (!string.Equals(await verificar.ExecuteScalarAsync() as string, nome, StringComparison.Ordinal))
                throw new InvalidOperationException("O banco selecionado não é o de teste.");
        }

        // Usar outra conexão para que o provedor retenha a configuração original.
        // Esquema descartável criado pelo modelo atual. Não altera as migrações.
        await using (var esquema = new SimonAguasContexto(opcoes))
        {
            await esquema.Database.EnsureCreatedAsync();
        }

        await ConferirPepsAsync(opcoes);
        await ConferirSincronizacaoAsync(opcoes);
        await ConferirEmprestimosAsync(opcoes);
        await ConferirVendaComEmprestimoAsync(opcoes);
        await ConferirTransferenciaAsync(opcoes);
        await TesteDevolucoes.ExecutarAsync(opcoes);
        await TesteEmprestimosOffline.ExecutarAsync(opcoes);
        await TesteConcorrencia.ExecutarAsync(opcoes);
    }
    finally
    {
        await ExecutarDdlAsync($"DROP DATABASE `{nome}`");
        Console.WriteLine("Banco isolado removido.");
    }
}

static void Conferir(bool passou, string descricao)
{
    if (!passou)
        throw new InvalidOperationException("Resultado inesperado - " + descricao);
    Console.WriteLine("OK - " + descricao);
}

static async Task ConferirPepsAsync(DbContextOptions<SimonAguasContexto> opcoes)
{
    var data = new DateTimeOffset(2026, 12, 27, 15, 0, 0, TimeSpan.Zero);
    var dia = new DateOnly(2026, 12, 27);
    var cliente = new Cliente { IdSincronizacao = Guid.NewGuid(), Nome = "Cliente PEPS", Ativo = true };
    var produto = new Produto
    {
        IdSincronizacao = Guid.NewGuid(), Nome = "Testeágua",
        PrecoTroca = 15m, ControlaEstoque = true, Ativo = true
    };
    await using (var db = new SimonAguasContexto(opcoes))
    {
        db.Clientes.Add(cliente);
        db.Produtos.Add(produto);
        db.CategoriasDespesa.Add(new CategoriaDespesa
        {
            IdSincronizacao = Guid.NewGuid(), Nome = "Compra de água", Ativo = true
        });
        await db.SaveChangesAsync();
    }

    async Task ComprarAsync(int quantidade, decimal custo, int horas)
    {
        await using var db = new SimonAguasContexto(opcoes);
        var r = await new EstoqueServico(db).RegistrarEntradaAsync(new RegistrarEntradaDto
        {
            IdSincronizacao = Guid.NewGuid(), ProdutoId = produto.Id,
            Quantidade = quantidade, CustoUnitario = custo, DataMovimentacao = data.AddHours(horas)
        });
        if (r.Erro != null) throw new InvalidOperationException(r.Erro);
        Conferir(r.Movimentacao?.DespesaId != null && !r.JaExistia,
            $"Compra de {quantidade} unidades a R$ {custo:F2} com despesa vinculada");
    }

    async Task<int> VenderAsync(Guid chave, int quantidade, int minutos, bool repetida = false)
    {
        await using var db = new SimonAguasContexto(opcoes);
        var r = await new VendaServico(db).RegistrarAsync(new CriarVendaDto
        {
            IdSincronizacao = chave, ClienteId = cliente.Id, DataVenda = data.AddMinutes(minutos),
            VaziosDevolvidos = quantidade, FormaPagamento = FormaPagamento.Dinheiro,
            Itens = [new CriarItemVendaDto
            {
                ProdutoId = produto.Id, Modalidade = ModalidadeVenda.Troca, Quantidade = quantidade
            }]
        });
        if (r.Erro != null || r.Venda is null)
            throw new InvalidOperationException(r.Erro ?? "A venda não foi criada.");
        if (r.JaExistia != repetida)
            throw new InvalidOperationException("Falha na verificação de venda repetida.");
        return r.Venda.Id;
    }

    await ComprarAsync(2, 11m, -2);
    await ComprarAsync(10, 13m, -1);
    var chave = Guid.NewGuid();
    var primeira = await VenderAsync(chave, 3, 0);
    Conferir(await VenderAsync(chave, 3, 0, repetida: true) == primeira,
        "Reenvio retorna a mesma venda");

    // Contexto novo para verificar os dados realmente persistidos.
    await using (var db = new SimonAguasContexto(opcoes))
    {
        var itens = await db.ItensVenda.AsNoTracking().Where(i => i.VendaId == primeira)
            .OrderBy(i => i.CustoUnitario).ToListAsync();
        Conferir(itens.Count == 2 && itens[0].Quantidade == 2 && itens[0].CustoUnitario == 11m &&
            itens[1].Quantidade == 1 && itens[1].CustoUnitario == 13m,
            "Custo gravado de R$ 35,00 (2 x 11 + 1 x 13)");
        var saidas = await db.MovimentacoesEstoque.AsNoTracking()
            .Where(m => m.Tipo == TipoMovimentacao.Saida).ToListAsync();
        Conferir(saidas.Count == 2 && itens.All(i => saidas.Any(m => m.ItemVendaId == i.Id &&
            m.Quantidade == i.Quantidade && m.CustoUnitario == i.CustoUnitario)),
            "Estoque baixado por custo, sem duplicação");
        Conferir(await db.Vendas.CountAsync() == 1 && await db.Pagamentos.CountAsync() == 1 &&
            await db.Despesas.CountAsync() == 2, "Uma venda, um pagamento e duas despesas");
        var exibida = await new VendaServico(db).BuscarPorIdAsync(primeira);
        Conferir(exibida is not null && exibida.Itens.Count == 1 &&
            exibida.Itens[0].Quantidade == 3 && exibida.Itens[0].Subtotal == 45m,
            "Histórico mostra uma linha de 3 garrafões");
        var rel = await new RelatorioServico(db).ObterResumoDiarioAsync(dia);
        Conferir(rel.TotalVendido == 45m && rel.TotalRecebido == 45m &&
            rel.CustoProdutosVendidos == 35m && rel.LucroBruto == 10m && rel.LucroEstimado == 10m,
            "Venda de R$ 45,00, custo de R$ 35,00 e lucro bruto de R$ 10,00");
        Conferir(rel.TotalCompraAgua == 152m && rel.SaldoCaixa == -107m,
            "Compras lançadas no caixa sem descontar duas vezes no lucro");
    }

    var segunda = await VenderAsync(Guid.NewGuid(), 1, 10);
    await using (var db = new SimonAguasContexto(opcoes))
    {
        var item = await db.ItensVenda.SingleAsync(i => i.VendaId == segunda);
        Conferir(item.CustoUnitario == 13m && item.Quantidade == 1,
            "Venda seguinte usa o lote de R$ 13,00");
        var rel = await new RelatorioServico(db).ObterResumoDiarioAsync(dia);
        Conferir(rel.QuantidadeVendas == 2 && rel.GarrafoesVendidos == 4 &&
            rel.TotalVendido == 60m && rel.CustoProdutosVendidos == 48m && rel.LucroBruto == 12m,
            "Duas vendas, 4 garrafões e lucro bruto acumulado de R$ 12,00");
    }
}


// Aciona as ações do controller em contextos independentes.
// O pipeline HTTP, o cookie e o token CSRF são testados separadamente.
static async Task ConferirSincronizacaoAsync(DbContextOptions<SimonAguasContexto> opcoes)
{
    int clienteId, produtoId;
    await using (var db = new SimonAguasContexto(opcoes))
    {
        clienteId = await db.Clientes.Select(c => c.Id).SingleAsync();
        produtoId = await db.Produtos.Select(p => p.Id).SingleAsync();
    }

    var data = new DateTimeOffset(2026, 12, 28, 10, 30, 0, TimeSpan.FromHours(-3)).AddTicks(1234567);
    var chaveVenda = Guid.NewGuid();
    var chavePagamento = Guid.NewGuid();

    CriarVendaDto Venda() => new()
    {
        IdSincronizacao = chaveVenda,
        ClienteId = clienteId,
        DataVenda = data,
        TipoPendencia = TipoPendencia.Fiado,
        DataVencimento = new DateOnly(2027, 1, 4),
        VaziosDevolvidos = 1,
        Itens = [new CriarItemVendaDto
        {
            ProdutoId = produtoId, Modalidade = ModalidadeVenda.Troca,
            Quantidade = 1, PrecoUnitarioEsperado = 15m
        }]
    };

    RegistrarPagamentoDto Pagamento() => new()
    {
        IdSincronizacao = chavePagamento, FormaPagamento = FormaPagamento.Pix,
        Valor = 15m, DataPagamento = data.AddHours(1)
    };

    async Task EnviarAsync(string caso, int esperado, Func<SincronizacaoController, Task<IActionResult>> acao)
    {
        await using var db = new SimonAguasContexto(opcoes);
        var controller = new SincronizacaoController(db, new VendaServico(db), new ContaReceberServico(db));
        var resposta = await acao(controller);
        var codigo = (resposta as ObjectResult)?.StatusCode;
        Conferir(codigo == esperado, $"{caso} (esperado {esperado}, recebido {codigo})");
    }

    var semId = Venda();
    semId.IdSincronizacao = null;
    await EnviarAsync("Recusa venda sem identificador", 400, c => c.SincronizarVenda(semId));
    var semPreco = Venda();
    semPreco.Itens[0].PrecoUnitarioEsperado = null;
    await EnviarAsync("Recusa venda sem preço salvo", 400, c => c.SincronizarVenda(semPreco));
    await EnviarAsync("Pagamento deve aguardar a venda", 409,
        c => c.SincronizarPagamento(chaveVenda, Pagamento()));

    await EnviarAsync("Registra a venda fiada", 201, c => c.SincronizarVenda(Venda()));
    await EnviarAsync("Reconhece o reenvio da venda", 200, c => c.SincronizarVenda(Venda()));
    var diferente = Venda();
    diferente.Itens[0].Quantidade = 2;
    await EnviarAsync("Mesmo ID com outra quantidade", 409, c => c.SincronizarVenda(diferente));
    await EnviarAsync("Registra a quitação por Pix", 201,
        c => c.SincronizarPagamento(chaveVenda, Pagamento()));
    await EnviarAsync("Reconhece o reenvio do Pix", 200,
        c => c.SincronizarPagamento(chaveVenda, Pagamento()));
    var alterado = Pagamento();
    alterado.Valor = 14m;
    await EnviarAsync("Mesmo ID de pagamento com outro valor", 409,
        c => c.SincronizarPagamento(chaveVenda, alterado));
    var outraData = Pagamento();
    outraData.DataPagamento = data.AddHours(2);
    await EnviarAsync("Mesmo ID de pagamento com outra data", 409,
        c => c.SincronizarPagamento(chaveVenda, outraData));

    await using (var db = new SimonAguasContexto(opcoes))
    {
        var produto = await db.Produtos.SingleAsync();
        produto.PrecoTroca = 16m;
        await db.SaveChangesAsync();
    }
    await EnviarAsync("Reconhece venda já quitada após reajuste", 200, c => c.SincronizarVenda(Venda()));
    var desatualizada = Venda();
    desatualizada.IdSincronizacao = Guid.NewGuid();
    await EnviarAsync("Sinaliza preço alterado sem registrar outra venda", 409,
        c => c.SincronizarVenda(desatualizada));

    await using (var db = new SimonAguasContexto(opcoes))
    {
        var venda = await db.Vendas.AsNoTracking().SingleAsync(v => v.IdSincronizacao == chaveVenda);
        var pg = await db.Pagamentos.AsNoTracking().SingleAsync(p => p.VendaId == venda.Id);
        var item = await db.ItensVenda.AsNoTracking().SingleAsync(i => i.VendaId == venda.Id);
        var saida = await db.MovimentacoesEstoque.AsNoTracking().SingleAsync(m => m.ItemVendaId == item.Id);
        Conferir(venda.ValorTotal == 15m && item.PrecoUnitario == 15m &&
            pg.IdSincronizacao == chavePagamento && pg.Valor == 15m &&
            pg.FormaPagamento == FormaPagamento.Pix && saida.Tipo == TipoMovimentacao.Saida &&
            saida.Quantidade == 1 && saida.CustoUnitario == 13m,
            "Uma venda, uma saída e uma quitação com valores originais");
        Conferir(venda.DataVenda.Ticks / 10 == data.UtcDateTime.Ticks / 10 &&
            pg.DataPagamento.Ticks / 10 == data.AddHours(1).UtcDateTime.Ticks / 10,
            "Horários do celular preservados em UTC");
        var rel = await new RelatorioServico(db).ObterResumoDiarioAsync(new DateOnly(2026, 12, 28));
        Conferir(rel.QuantidadeVendas == 1 && rel.GarrafoesVendidos == 1 &&
            rel.TotalVendido == 15m && rel.TotalPix == 15m && rel.TotalPendente == 0m &&
            rel.LucroBruto == 2m && await db.Vendas.CountAsync() == 3 &&
            await db.Pagamentos.CountAsync() == 3 && await db.MovimentacoesEstoque.CountAsync() == 6,
            "Totais e estoque conferidos após os reenvios");
    }
}


static async Task ConferirEmprestimosAsync(DbContextOptions<SimonAguasContexto> opcoes)
{
    await using var a = new SimonAguasContexto(opcoes);
    await using var b = new SimonAguasContexto(opcoes);
    var dia = new DateTime(2026, 12, 28, 10, 0, 0, DateTimeKind.Utc);
    int cliente = await a.Clientes.Select(c => c.Id).FirstAsync();
    int produto = await a.Produtos.Select(p => p.Id).FirstAsync();
    var original = new EmprestimoGarrafao(Guid.NewGuid(), cliente, produto, 3, dia);
    a.EmprestimosGarrafao.Add(original);
    await a.SaveChangesAsync();
    var copia = await b.EmprestimosGarrafao.SingleAsync(e => e.Id == original.Id);
    var primeira = Guid.NewGuid();
    var segunda = Guid.NewGuid();
    original.Devolver(primeira, produto, 2, dia);
    await a.SaveChangesAsync();

    copia.Devolver(segunda, produto, 2, dia);
    try
    {
        await b.SaveChangesAsync();
        throw new InvalidOperationException("A segunda sessão conseguiu gravar com saldo desatualizado.");
    }
    catch (DbUpdateConcurrencyException erro)
    {
        if (!erro.Entries.Any(x => x.Entity is EmprestimoGarrafao)) throw;
        Console.WriteLine("OK - MySQL recusou a segunda devolução com saldo desatualizado");
    }

    await using var consulta = new SimonAguasContexto(opcoes);
    var salvo = await consulta.EmprestimosGarrafao.AsNoTracking()
        .Include(e => e.Devolucoes).SingleAsync(e => e.Id == original.Id);
    if (salvo.Saldo != 1 || salvo.Devolucoes.Count != 1 ||
        salvo.Devolucoes.Single().IdSincronizacao != primeira ||
        salvo.Devolucoes.Single().Quantidade != 2 ||
        await consulta.DevolucoesGarrafao.AnyAsync(d => d.IdSincronizacao == segunda))
        throw new InvalidOperationException("Saldo ou histórico incorreto após conflito de devoluções.");
    Console.WriteLine("OK - Saldo de 1 garrafão e somente a primeira devolução gravada");
}

static async Task ConferirVendaComEmprestimoAsync(DbContextOptions<SimonAguasContexto> opcoes)
{
    int cliente, natura, fort;
    await using (var db = new SimonAguasContexto(opcoes))
    {
        cliente = await db.Clientes.Select(x => x.Id).SingleAsync();
        natura = await db.Produtos.Select(x => x.Id).SingleAsync();
        var produto = new Produto { Nome = "Demoágua", IdSincronizacao = Guid.NewGuid(),
            PrecoTroca = 6m, PrecoCompleto = 26m, Ativo = true, ControlaEstoque = false };
        db.Produtos.Add(produto);
        await db.SaveChangesAsync();
        fort = produto.Id;
    }

    var dto = new CriarVendaDto
    {
        ClienteId = cliente, IdSincronizacao = Guid.NewGuid(), VaziosDevolvidos = 1,
        DataVenda = new DateTimeOffset(2026, 12, 29, 14, 0, 0, TimeSpan.Zero),
        FormaPagamento = FormaPagamento.Dinheiro, Entrega = true,
        Itens = [
            new() { ProdutoId = fort, Modalidade = ModalidadeVenda.Troca, Quantidade = 2 },
            new() { ProdutoId = natura, Modalidade = ModalidadeVenda.Troca, Quantidade = 1 },
            new() { ProdutoId = fort, Modalidade = ModalidadeVenda.GarrafaoCompleto, Quantidade = 1 }
        ]
    };
    async Task<(Venda? Venda, string? Erro, bool JaExistia)> Registrar()
    {
        await using var db = new SimonAguasContexto(opcoes);
        return await new VendaServico(db).RegistrarAsync(dto);
    }

    var ambiguo = await Registrar();
    Conferir(ambiguo.Erro != null && ambiguo.Venda == null,
        "Troca mista parcial exige a marca dos vazios");
    dto.VaziosPorProduto = [new() { ProdutoId = natura, Quantidade = 1 }];
    var registro = await Registrar();
    var venda = registro.Venda ?? throw new InvalidOperationException(registro.Erro);
    // No teste de sincronização anterior a Testeágua foi reajustada para 16.
    Conferir(!registro.JaExistia && venda.ValorTotal == 54m,
        "Sem cobrança extra pelo empréstimo na venda mista");
    await using (var db = new SimonAguasContexto(opcoes))
    {
        var e = await db.EmprestimosGarrafao.SingleAsync(x => x.VendaId == venda.Id);
        Conferir(e.ProdutoId == fort && e.ClienteId == cliente && e.Quantidade == 2 && e.Saldo == 2,
            "Apenas os dois garrafões de troca da Demoágua ficaram emprestados");
        e.Devolver(Guid.NewGuid(), fort, 1, venda.DataVenda.AddDays(1));
        await db.SaveChangesAsync();
    }
    var repetida = await Registrar();
    Conferir(repetida.JaExistia && repetida.Venda?.Id == venda.Id,
        "Reenvio aceito após devolução parcial");
    dto.VaziosPorProduto = [new() { ProdutoId = fort, Quantidade = 1 }];
    var conflito = await Registrar();
    Conferir(conflito.Erro != null && conflito.Venda == null,
        "Recusa alterar a marca devolvida com o mesmo identificador");
    await using var leitura = new SimonAguasContexto(opcoes);
    var salvo = await leitura.EmprestimosGarrafao.SingleAsync(e => e.VendaId == venda.Id);
    Conferir(salvo.Saldo == 1 && salvo.Quantidade == 2 &&
        await leitura.Pagamentos.CountAsync(p => p.VendaId == venda.Id) == 1 &&
        !await leitura.ContasReceber.AnyAsync(c => c.VendaId == venda.Id) &&
        await leitura.Vendas.CountAsync() == 4,
        "Saldo preservado, pagamento único e nenhuma dívida financeira");
}

static async Task ConferirTransferenciaAsync(DbContextOptions<SimonAguasContexto> opcoes)
{
    int cliente, produto;
    await using (var db = new SimonAguasContexto(opcoes))
    {
        cliente = await db.Clientes.Select(x => x.Id).SingleAsync();
        var p = await db.Produtos.SingleAsync(x => x.Nome == "Testeágua");
        p.PrecoTroca = 15m;
        p.AdicionalTransferencia = 1m;
        produto = p.Id;
        await db.SaveChangesAsync();
    }
    var dto = new CriarVendaDto
    {
        IdSincronizacao = Guid.NewGuid(), ClienteId = cliente, Entrega = true,
        DataVenda = new DateTimeOffset(2026, 12, 30, 15, 0, 0, TimeSpan.Zero),
        FormaPagamento = FormaPagamento.Pix, VaziosDevolvidos = 0,
        Itens = [new() { ProdutoId = produto, Modalidade = ModalidadeVenda.Transferencia,
            Quantidade = 2, PrecoUnitarioEsperado = 16m, AvisoRegistrado = true, RecusouCompra = true }]
    };
    int id;
    await using (var db = new SimonAguasContexto(opcoes))
    {
        var r = await new VendaServico(db).RegistrarAsync(dto);
        var venda = r.Venda ?? throw new InvalidOperationException(r.Erro);
        id = venda.Id;
        Conferir(venda.ValorTotal == 32m && !r.JaExistia, "Transferência de duas unidades por R$ 32");
    }
    await using (var db = new SimonAguasContexto(opcoes))
    {
        var p = await db.Produtos.SingleAsync(x => x.Id == produto);
        p.AdicionalTransferencia = 2m;
        await db.SaveChangesAsync();
    }
    await using var leitura = new SimonAguasContexto(opcoes);
    var servico = new VendaServico(leitura);
    var repetida = await servico.RegistrarAsync(dto);
    Conferir(repetida.JaExistia && repetida.Venda?.Id == id, "Reenvio após alterar o adicional");
    var historico = await servico.BuscarPorIdAsync(id) ?? throw new InvalidOperationException("Venda ausente");
    var item = historico.Itens.Single();
    Conferir(item.PrecoBase == 15m && item.AdicionalUnitario == 1m && item.Subtotal == 32m &&
        historico.TotalAdicionalTransferencia == 2m && historico.RetornosTransferencia == 2 &&
        item.AvisoRegistrado == true && item.RecusouCompra == true,
        "Histórico mantém o adicional, os retornos e as informações originais");
    Conferir(!await leitura.EmprestimosGarrafao.AnyAsync(e => e.VendaId == id) &&
        await leitura.MovimentacoesEstoque.Where(m => m.ItemVenda != null && m.ItemVenda.VendaId == id)
            .SumAsync(m => m.Quantidade) == 2 &&
        await leitura.Pagamentos.Where(p => p.VendaId == id).SumAsync(p => p.Valor) == 32m,
        "Duas saídas, nenhum empréstimo e recebimento sem duplicação");
    var resumo = await new RelatorioServico(leitura).ObterResumoDiarioAsync(new DateOnly(2026, 12, 30));
    Conferir(resumo.TotalVendido == 32m && resumo.TotalAdicionalTransferencia == 2m &&
        resumo.GarrafoesTransferidos == 2 && resumo.LucroBruto == 6m,
        "Adicional destacado sem dupla contagem, custo PEPS de R$ 26");
}
