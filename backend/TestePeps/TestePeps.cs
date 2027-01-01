using SimonAguas.API.Servicos;
using Entrada = SimonAguas.API.Servicos.FilaPeps.Entrada;
using Faixa = SimonAguas.API.Servicos.FilaPeps.Faixa;

// Testa o mesmo arquivo da API, sem conexão com o MySQL.
var hoje = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
var ontem = hoje.AddDays(-1);
var amanha = hoje.AddDays(1);
int total = 0;

void Conferir(string caso, List<Faixa> obtidas, params Faixa[] esperadas)
{
    if (!obtidas.SequenceEqual(esperadas))
        throw new Exception($"Falha em {caso}. Resultado obtido = {string.Join(", ", obtidas)}");
    Console.WriteLine($"OK - {caso}");
    total++;
}

Entrada[] compras = [new(2, hoje, 10, 13m), new(1, ontem, 10, 11m)];
var fila = new FilaPeps(compras, [(11m, 8L)], hoje);
var mista = fila.Retirar(3);
Conferir("Venda com dois custos", mista, new Faixa(2, 11m), new Faixa(1, 13m));
if (mista.Sum(p => p.Custo * p.Quantidade) != 35m)
    throw new Exception("O custo da venda deve ser R$ 35,00.");
Conferir("Segundo item não reutiliza o primeiro lote", fila.Retirar(9), new Faixa(9, 13m));
Conferir("Estoque esgotado", fila.Retirar(1), new Faixa(1, null));

var outraVenda = new FilaPeps(compras, [(11m, 10L), (13m, 1L)], hoje);
Conferir("Nova venda após a baixa anterior", outraVenda.Retirar(1), new Faixa(1, 13m));

var inicial = new FilaPeps(
    [new(4, ontem, 20, 11m), new(5, ontem, 10, 11m), new(7, hoje, 10, 13m)],
    [(11m, 7L)], hoje);
Conferir("30 entradas menos 7 saídas deixam 23 unidades antigas", inicial.Retirar(24),
    new Faixa(23, 11m), new Faixa(1, 13m));

var parcial = new FilaPeps(compras, [(11m, 10L), (13m, 9L)], hoje);
Conferir("Somente a parte descoberta fica sem custo", parcial.Retirar(3),
    new Faixa(1, 13m), new Faixa(2, null));

var futura = new FilaPeps([new(3, amanha, 4, 15m)], [], hoje);
Conferir("Ignora compra futura", futura.Retirar(1), new Faixa(1, null));

var repetida = new FilaPeps(
    [new(5, hoje, 3, 11m), new(3, hoje, 2, 11m), new(4, hoje, 1, 13m)],
    [(11m, 1L)], hoje);
Conferir("Desempate pelo ID e volta ao preço antigo", repetida.Retirar(4),
    new Faixa(1, 11m), new Faixa(1, 13m), new Faixa(2, 11m));

var legado = new FilaPeps(compras, [(null, 8L)], hoje);
Conferir("Saídas sem custo também reduzem o saldo", legado.Retirar(3),
    new Faixa(2, 11m), new Faixa(1, 13m));

var atrasada = new FilaPeps(compras, [(11m, 10L), (13m, 1L)], ontem);
Conferir("Venda atrasada preserva as baixas confirmadas", atrasada.Retirar(1), new Faixa(1, null));

var semHistorico = new FilaPeps([], [], hoje);
Conferir("Sem histórico de compras", semHistorico.Retirar(2), new Faixa(2, null));
Console.WriteLine($"{total} testes do PEPS passaram.");
