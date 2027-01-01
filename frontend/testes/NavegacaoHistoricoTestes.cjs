const { test } = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const path = require('node:path');
const codigo = fs.readFileSync(path.join(__dirname, '../public/app.js'), 'utf8');
const trecho = codigo.slice(codigo.indexOf('const rotas ='), codigo.indexOf('function abas('));

function ambiente() {
  let entradas = [null], indice = 0, callback, confirmar = true, pausa = true;
  const history = {
    get state() { return entradas[indice]; },
    replaceState(s) { entradas[indice] = s; },
    pushState(s) { entradas.splice(++indice, Infinity, s); },
    go(delta) { indice += delta; return callback({ state: this.state }); }
  };
  const el = () => ({ hidden: false, innerHTML: '', remove() {} });
  const ctx = vm.createContext({
    window: { history, addEventListener: (nome, fn) => { assert.equal(nome, 'popstate'); callback = fn; }, confirm: () => confirmar, scrollTo() {} },
    crypto: require('node:crypto').webcrypto,
    document: { body: {} }, $: el, offline: true, snapshotValido: () => true, login: () => {},
    sessao: { usuario: 'Teste', trocaObrigatoria: false },
    local: { usuario: 'Teste', dados: { clientes: [], produtos: [] } },
    telaAtual: '', pedido: null, pendente: null, enviando: false, liberarAssistente: null, pausarAssistente: null,
    clientesVisiveis: [], versao: 0, encerrarAssistente() {}, descartarRetornoAssistente() {},
    aviso() {}, icone: () => '', seguro: s => s, cabecalhoTema() {}, estadoLocal() {}, opcaoTema: '',
    exibir() {}, criarPedido: () => ({ linhas: [{ q: 0 }] }), contasLocais: () => [], venda: () => '', pagamento: () => '',
    mostrarAssistente() {}
  });
  vm.runInContext(trecho, ctx);
  return { ctx, history, abrir: (t, p) => ctx.abrir(t, p), comprimento: () => entradas.length,
    confirmar: v => { confirmar = v; }, pausar: v => { pausa = v; ctx.liberarAssistente = () => {}; ctx.pausarAssistente = () => pausa; },
    back: () => history.go(-1), forward: () => history.go(1) };
}
test('Voltar e avançar restauram telas e filtros, sem duplicar a mesma rota', async () => {
  const a = ambiente();
  await a.abrir('inicio'); await a.abrir('clientes'); await a.abrir('ficha', 12);
  assert.equal(a.comprimento(), 3);
  await a.abrir('ficha', '12'); assert.equal(a.comprimento(), 3);
  await a.back(); assert.equal(a.ctx.telaAtual, 'clientes');
  await a.back(); assert.equal(a.ctx.telaAtual, 'inicio');
  await a.forward(); await a.forward();
  assert.equal(a.ctx.telaAtual, 'ficha'); assert.equal(a.history.state.periodo, '12');
  assert.deepEqual(Object.keys(a.history.state).sort(), ['indice','periodo','simon','tela']);
});
test('Voltar do pagamento conserva pedido; avançar exige nova validação', async () => {
  const a = ambiente(); await a.abrir('inicio'); await a.abrir('venda');
  const pedido = a.ctx.pedido; pedido.linhas[0].q = 2;
  await a.abrir('pagamento'); await a.back();
  assert.equal(a.ctx.telaAtual, 'venda'); assert.equal(a.ctx.pedido, pedido);
  await a.forward();
  assert.equal(a.ctx.telaAtual, 'venda'); assert.equal(a.ctx.pedido, pedido);
  assert.equal(a.history.state.tela, 'venda');
});
test('Recusar descarte ou processamento pendente preserva a tela e o histórico', async () => {
  const a = ambiente(); await a.abrir('inicio'); await a.abrir('venda');
  a.ctx.pedido.linhas[0].q = 1; a.confirmar(false);
  await a.back(); assert.equal(a.history.state.tela, 'venda'); assert.equal(a.ctx.pedido.linhas[0].q, 1);
  a.confirmar(true); a.ctx.enviando = true;
  await a.back(); assert.equal(a.history.state.tela, 'venda');
  a.ctx.enviando = false; await a.back();
  assert.equal(a.ctx.telaAtual, 'inicio'); assert.equal(a.ctx.pedido, null);
});
test('Assistente ocupado impede voltar; sessão encerrada não restaura telas privadas', async () => {
  const a = ambiente(); await a.abrir('inicio'); a.ctx.offline = false; await a.abrir('assistente');
  a.pausar(false); await a.back();
  assert.equal(a.history.state.tela, 'assistente'); assert.equal(a.ctx.telaAtual, 'assistente');
  a.ctx.sessao = null; vm.runInContext('reiniciarHistorico()', a.ctx);
  await a.back(); assert.equal(a.ctx.sessao, null);
});
