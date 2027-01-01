const $ = seletor => document.querySelector(seletor);
const main = $('main');
const auth = 'autenticacao/';
let liberarAssistente = null;
let retornoAssistente = null;
let pausarAssistente = null;
let sessao, versao = 0, enviando = false, telaAtual = null, reconectando = false;
const moeda = n => n == null ? 'Indisponível' : n.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' });
const somar = lista => lista.reduce((total, c) => total + c.saldoPendente, 0);
const seguro = s => String(s).replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;');
const icones = {
  lua: 'M20.9 13.3A9 9 0 0 1 10.7 3.1 9 9 0 1 0 20.9 13.3Z',
  sol: 'M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1.5 1.5m11 11L19 19M5 19l1.5-1.5m11-11L19 5M12 7a5 5 0 1 0 0 10 5 5 0 0 0 0-10Z',
  caminhao: 'M2 17V5h12v12H8m6-9h4l4 5v4h-2m-6 0h2M8 17a2 2 0 1 1-4 0 2 2 0 1 1 4 0m12 0a2 2 0 1 1-4 0 2 2 0 1 1 4 0',
  recibo: 'M4 3h16v19l-4-2-4 2-4-2-4 2ZM8 8h8M8 12h8M8 16h4',
  pdf: 'M14 3H5v18h14V8l-5-5v5h5M12 10v7m-3-3 3 3 3-3',
  buscaExtrato: 'M18 10a7 7 0 1 1-14 0 7 7 0 1 1 14 0m-2 5 5 6',
  espera: 'M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0M12 6v6l4 2',
  entrada: 'M19 5 5 19M5 6v13h13',
  clientes: 'M14 7a4 4 0 1 1-8 0 4 4 0 1 1 8 0M2 21a8 7 0 0 1 16 0M17 4q6 4 0 7M19 15q3 1 3 6',
  mais: 'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
  inicio: 'M3 10 12 3l9 7v11h-6v-7H9v7H3Z',
  receber: 'M3 5h18v14H3zM3 10h18m-14 5h3',
  financeiro: 'M4 3v18h17M9 16v-5m5 5V5m5 11V9',
  conta: 'M16 7a4 4 0 1 1-8 0 4 4 0 1 1 8 0M4 21a8 7 0 0 1 16 0',
  seta: 'M5 19 19 5M6 5h13v13',
  assistente: 'M12 3v4m-1-4a1 1 0 1 1 2 0 1 1 0 0 1-2 0M5 11a4 4 0 0 1 4-4h6a4 4 0 0 1 4 4v6a4 4 0 0 1-4 4H9a4 4 0 0 1-4-4zM5 12H3v5h2m14-5h2v5h-2M9 13h.01M15 13h.01M10 17h4',
  anexo: 'M8 13l6-6a3 3 0 0 1 4 4l-8 8a5 5 0 0 1-7-7l9-9m-5 13 8-8',
  imagem: 'M3 4h18v16H3zM8 9h.01M3 17l5-5 4 4 3-3 6 6',
  enviar: 'M3 3l18 9-18 9 4-9-4-9m4 9h14',
  limpar: 'M3 6h18m-15 0 1 15h10l1-15M9 6V3h6v3',
  fechar: 'M6 6l12 12M18 6 6 18',
  recortar: 'M6 3v15h15M3 6h15v15'
};
function icone(k) {
  return `<svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="${icones[k]}"/></svg>`;
}
// Preferências locais, isoladas por usuário neste navegador.
const preferenciasTema = new Map();
function chaveTema(tipo) {
  return 'simon.tema.v1.' + tipo + ':' + encodeURIComponent(String(sessao?.usuario || '').toLocaleLowerCase('pt-BR'));
}
function lerTema(tipo) {
  const chave = chaveTema(tipo);
  try { return localStorage.getItem(chave) ?? preferenciasTema.get(chave); }
  catch { return preferenciasTema.get(chave); }
}
function salvarTema(tipo, valor) {
  const chave = chaveTema(tipo);
  preferenciasTema.set(chave, valor);
  try { localStorage.setItem(chave, valor); } catch { /* mantém preferência em memória */ }
}
function atualizarBotoesTema() {
  const escuro = document.documentElement.dataset.tema === 'escuro';
  const acao = escuro ? 'Ativar modo claro' : 'Ativar modo noturno';
  for (const b of document.querySelectorAll('[data-tema-alternar]')) {
    b.setAttribute('aria-label', acao);
    b.setAttribute('aria-pressed', String(escuro));
    b.title = acao;
    b.innerHTML = icone(escuro ? 'sol' : 'lua') +
      (b.id === 'temaCabecalho' ? '' : '<span>Modo noturno</span><b>' + (escuro ? 'Ativado' : 'Desativado') + '</b>');
  }
}
function aplicarTema() {
  document.documentElement.dataset.tema = sessao && lerTema('modo') === 'escuro' ? 'escuro' : 'claro';
  atualizarBotoesTema();
}
function alternarTema() {
  if (!sessao || sessao.trocaObrigatoria) return;
  salvarTema('modo', document.documentElement.dataset.tema === 'escuro' ? 'claro' : 'escuro');
  aplicarTema();
}
function cabecalhoTema(tela) {
  let b = $('#temaCabecalho');
  if (!b) {
    const conta = $('#conta');
    const grupo = document.createElement('div');
    grupo.className = 'acoes-cabecalho';
    conta.before(grupo);
    b = document.createElement('button');
    b.id = 'temaCabecalho';
    b.type = 'button';
    b.dataset.temaAlternar = '';
    grupo.append(b, conta);
  }
  b.hidden = tela !== 'inicio' || !!sessao?.trocaObrigatoria;
  aplicarTema();
}
const opcaoTema = '<button type="button" class="item tema-opcao" data-tema-alternar></button>';
function anunciarTema() {
  if (!sessao || sessao.trocaObrigatoria || telaAtual !== 'inicio' || lerTema('aviso') === 'sim') return;
  const banner = document.createElement('aside');
  banner.id = 'novidadeTema';
  banner.setAttribute('role', 'status');
  banner.innerHTML = icone('lua') + '<div><b>Novo: modo noturno!</b><small>Alterne pelo ícone ao lado do seu nome ou no menu Mais.</small></div><button type="button" data-tema-fechar aria-label="Fechar aviso">' + icone('fechar') + '</button>';
  $('header').after(banner);
  salvarTema('aviso', 'sim');
}
function aviso(msg = '', ok = false) {
  const a = $('#aviso');
  a.textContent = msg;
  a.hidden = !msg;
  a.className = ok ? 'ok' : '';
}
async function api(rota, dados, metodo = "POST") {
  const op = { cache: 'no-store', credentials: 'same-origin', redirect: 'error' };
  if (dados) {
    const { token } = await api(auth + 'csrf');
    op.method = metodo;
    op.headers = { 'X-CSRF-TOKEN': token, 'Content-Type': 'application/json' };
    op.body = JSON.stringify(dados);
  }
  let r;
  try { r = await fetch('/api/' + rota, { ...op, signal: AbortSignal.timeout(15000) }) }
  catch { offline = true; estadoLocal(); throw Object.assign(Error('Sem conexão com a API. Confira a internet e tente novamente.'), { semConexao: true }) }
  if (r.status === 204) return;
  const raw = await r.text();
  let json;
  try { json = JSON.parse(raw) } catch { json = null }
  const detalhe = r.status === 400 && typeof json === 'string' ? json :
    r.status === 400 && !json && raw.length < 300 ? raw : null;
  if (!r.ok) {
    const mensagens = { 401: 'Confira o usuário e a senha.', 403: 'Acesso restrito. Confira sua conta.', 429: 'Muitas tentativas. Aguarde antes de tentar novamente.' };
    throw Object.assign(Error(mensagens[r.status] || detalhe || json?.mensagem || 'Não foi possível concluir. Tente novamente.'), { status: r.status });
  }
  if (!json) throw Error('Resposta inesperada da API.');
  return json;
}
function senha(id, label, nova = false) {
  return `<label for="${id}">${label}</label><div class="campo"><input required maxlength="128" id="${id}" name="${id}" type="password" autocomplete="${nova ? 'new' : 'current'}-password"><button type="button" data-ver="${id}" aria-label="Mostrar ${label}">Mostrar</button></div>`;
}
function exibir(html) {
  main.innerHTML = html;
  atualizarBotoesTema();
  const titulo = $('h1');
  if (titulo) { titulo.tabIndex = -1; titulo.focus({ preventScroll: true }) }
}
function login(msg = '', ok = false) {
  encerrarAssistente();
  descartarRetornoAssistente();
  versao++;
  pedido = null; clientesVisiveis = []; pendente = null;
  sessao = null; reiniciarHistorico(); descartarSnapshotLocal(); $('#novidadeTema')?.remove(); aplicarTema(); estadoLocal();
  $('header').hidden = $('nav').hidden = true;
  $('#conta').textContent = '';
  document.body.className = 'acesso';
  exibir(`<img class="logo" src="logo.png" alt="Simon Águas"><form id="entrar">
 <label for="usuario">Usuário</label><input id="usuario" name="usuario" maxlength="256" required autocomplete="username" spellcheck="false" autocapitalize="none">
 ${senha('senha', 'Senha')}<button class="acao">Entrar</button></form>`);
  aviso(msg, ok);
}
function conta() {
  exibir(`<h1>${sessao.trocaObrigatoria ? 'Primeiro acesso' : 'Minha conta'}</h1>
 <p class="muted">${sessao.trocaObrigatoria ? 'Digite a senha temporária e escolha sua senha pessoal.' : 'Depois de alterar a senha, entre novamente em todos os aparelhos.'}</p>
 <form id="alterar">
 ${senha('senhaAtual', sessao.trocaObrigatoria ? 'Senha temporária' : 'Senha atual')}
 ${senha('novaSenha', 'Nova senha', true)}
 ${senha('confirmacaoNovaSenha', 'Confirme a nova senha', true)}
 <small>Use de 15 a 128 caracteres, com maiúscula, minúscula e número.</small>
 <button class="acao">Alterar senha</button></form><button class="sair" id="sair">Sair da conta</button>`);
}
function saldo(r) {
  return `<button class="saldo" data-go="financeiro">${icone('seta')}Saldo de hoje<strong>${moeda(r.saldoCaixa)}</strong></button>`;
}
const item = (nome, valor, sub = '') => `<div class="item"><span>${seguro(nome)}<small>${seguro(sub)}</small></span><b>${seguro(valor)}</b></div>`;
const rotas = { inicio: 'Início', clientes: 'Clientes', financeiro: 'Financeiro', assistente: 'Assistente', mais: 'Mais' };
// Histórico da sessão atual: somente nomes de telas, filtros e IDs de rota.
// Nenhum dado de formulário, cliente, credencial ou comando é serializado.
const telasHistorico = new Set([...Object.keys(rotas), 'conta', 'ficha', 'editar', 'novo',
  'venda', 'pagamento', 'receber', 'quitar', 'garrafoes', 'devolver', 'estoque',
  'novaCompra', 'detalheCompra', 'despesas', 'novaDespesa', 'detalheDespesa', 'entregas', 'extrato']);
let chaveHistorico = null, rotaHistorico = null;
function reiniciarHistorico() {
  chaveHistorico = null; rotaHistorico = null;
  window.history.replaceState(null, '');
}
function registrarHistorico(tela, periodo, destino = null) {
  if (!chaveHistorico) chaveHistorico = crypto.randomUUID();
  const rota = { simon: chaveHistorico, indice: destino?.indice ?? (rotaHistorico ? rotaHistorico.indice + 1 : 0), tela, periodo: String(periodo) };
  if (destino) {
    if (destino.tela !== tela || destino.periodo !== rota.periodo) window.history.replaceState(rota, '');
  } else if (!rotaHistorico) window.history.replaceState(rota, '');
  else if (rotaHistorico.tela === tela && rotaHistorico.periodo === rota.periodo) return;
  else window.history.pushState(rota, '');
  rotaHistorico = rota;
}
function restaurarHistorico(destino) {
  // A tentativa de Voltar foi recusada: retorna ao mesmo ponto sem inserir
  // outra tela ou eliminar as entradas de avançar.
  if (!rotaHistorico || window.history.state?.simon !== destino.simon ||
      window.history.state?.indice !== destino.indice) return;
  const delta = rotaHistorico.indice - destino.indice;
  if (delta) window.history.go(delta);
}
async function voltarPeloHistorico(evento) {
  if (!sessao || !rotaHistorico) return;
  const destino = evento.state;
  if (!destino || destino.simon !== chaveHistorico ||
      !Number.isSafeInteger(destino.indice) || destino.indice < 0 ||
      !telasHistorico.has(destino.tela) || typeof destino.periodo !== 'string') {
    // Uma entrada de outra sessão/recarga não pode reabrir telas privadas.
    // Substitui esta entrada, sem criar um bloqueio artificial para sair.
    if (enviando || pendente || pedido?.linhas.some(l => l.q) || liberarAssistente) {
      // Estado desconhecido: mantém a tela atual e começa novo histórico aqui.
      window.history.replaceState(rotaHistorico, '');
      return;
    }
    chaveHistorico = null; rotaHistorico = null;
    await abrir('inicio');
    return;
  }
  if (destino.indice === rotaHistorico.indice) return;
  const voltaVenda = pedido && ((telaAtual === 'pagamento' && destino.tela === 'venda') ||
    (telaAtual === 'venda' && destino.tela === 'pagamento'));
  if (enviando || pendente) {
    if (pendente) aviso('Confira a confirmação da operação antes de voltar.');
    restaurarHistorico(destino); return;
  }
  if (pedido?.linhas.some(l => l.q) && !voltaVenda &&
      !window.confirm('Sair e descartar esta venda em andamento?')) {
    restaurarHistorico(destino); return;
  }
  const aceito = await abrir(destino.tela, destino.periodo, destino);
  if (aceito === false) restaurarHistorico(destino);
}
window.addEventListener('popstate', voltarPeloHistorico);
async function abrir(tela, periodo = 'diario', destinoHistorico = null) {
  if (!sessao) return false;
  if (!telasHistorico.has(tela)) return false;
  if (sessao.trocaObrigatoria) { tela = 'conta'; periodo = 'diario'; }
  // O histórico não pode pular a validação do formulário de venda.
  if (destinoHistorico && tela === 'pagamento') {
    tela = pedido ? 'venda' : 'inicio'; periodo = pedido ? 'voltar' : 'diario';
  }
  const voltarVenda = destinoHistorico && telaAtual === 'pagamento' && tela === 'venda' && pedido;
  if (tela === 'pagamento' && !pedido) { tela = 'inicio'; periodo = 'diario'; }
  if (offline && !snapshotValido(local, sessao.usuario)) return login('Sessão offline expirada ou indisponível. Conecte-se para entrar.');
  if (sessao.trocaObrigatoria) {
    encerrarAssistente();
    descartarRetornoAssistente();
  } else if (liberarAssistente && pausarAssistente) {
    if (tela === 'assistente' && !offline) {
      registrarHistorico(tela, periodo, destinoHistorico); return;
    }
    if (!pausarAssistente()) return false;
  } else encerrarAssistente();
  if (tela !== 'inicio') $('#novidadeTema')?.remove();
  registrarHistorico(tela, periodo, destinoHistorico);
  if (voltarVenda) periodo = 'voltar';
  telaAtual = tela;
  if (tela !== 'venda' && tela !== 'pagamento') pedido = null;
  if (tela !== 'clientes') clientesVisiveis = [];
  pendente = null;
  const secao = tela === 'extrato' ? 'financeiro' : ['ficha', 'editar', 'novo'].includes(tela) ? 'clientes' : ['venda', 'pagamento', 'entregas'].includes(tela) ? 'inicio' : rotas[tela] ? tela : 'mais';
  const atual = ++versao;
  aviso();
  window.scrollTo(0, 0);
  document.body.className = '';
  $('header').hidden = false;
  $('#conta').innerHTML = icone('conta') + '<span>' + seguro(sessao.usuario) + '</span>';
  cabecalhoTema(tela);
  $('nav').hidden = sessao.trocaObrigatoria;
  $('nav').innerHTML = Object.entries(rotas).map(([k, t]) => `<button data-go="${k}" ${k === secao ? 'class="ativo" aria-current="page"' : ''}>${icone(k)}${t}</button>`).join('');
  estadoLocal();
  if (tela === 'assistente' && !offline) {
    mostrarAssistente();
    return;
  }
  if (offline) {
    if (!local || local.usuario !== sessao.usuario) { exibir('<p>Conecte-se para preparar os dados locais.</p>'); return; }
    if (tela === 'inicio' || tela === 'mais') { exibir('<h1>Modo offline</h1><p>Dados locais. Financeiro e estoque exigem conexão.</p><button class="acao" data-go="venda">Nova venda</button><div class="acoes-offline"><button class="suave" data-go="receber">A receber</button><button class="suave" id="sincronizarAgora">Tentar sincronizar</button></div>' + (tela === 'mais' ? opcaoTema : '')); return; }
    if (tela === 'venda') { if (periodo !== 'voltar' || !pedido) pedido = criarPedido(local.dados.clientes, local.dados.produtos.filter(p => p.ativo), contasLocais(), Number(periodo) || 0); exibir(venda()); return; }
    if (tela === 'pagamento') { exibir(pagamento()); return; }
    if (tela === 'receber') { exibir('<h1>A receber</h1>' + (contasLocais().filter(c => c.id > 0).map(cobranca).join('') || 'Sem contas disponíveis para quitação offline.')); return; }
    if (tela === 'quitar') { const c = contasLocais().find(c => c.id === Number(periodo)); if (c) { exibir(quitacao(c)); return; } }
    exibir('<h1>Conexão necessária</h1><button data-go="inicio">Voltar</button>'); return;
  }
  if (tela === 'conta') return conta();
  exibir('<p role="status">Carregando…</p>');
  try {
    let html = '';
    if (tela === 'mais') html = '<h1>Mais</h1>' + [['venda', 'Nova venda'], ['receber', 'A receber'], ['garrafoes', 'Garrafões emprestados'], ['despesas', 'Despesas'], ['estoque', 'Estoque e compras'], ['conta', 'Minha conta']].map(([k, t]) => `<button class="item" data-go="${k}">${t}</button>`).join('') + opcaoTema;
    if (tela === 'clientes') {
      const [lista, dividas, garrafas] = await Promise.all([api('clientes'), api('contasreceber'), api('emprestimos/resumo')]);
      if (atual !== versao) return;
      clientesVisiveis = lista.filter(c => c.ativo).map(c => ({ ...c, valor: somar(dividas.filter(d => d.clienteId === c.id)), saldo: garrafas.filter(g => g.clienteId === c.id).reduce((s, g) => s + g.saldo, 0) }));
      html = `<h1>Clientes</h1><label for="busca">Nome, apelido ou telefone</label><input id="busca" type="search" placeholder="Buscar cliente"><button class="acao" data-go="novo">+ Novo cliente</button><div id="lista">${listar('')}</div>`;
    }
    if (tela === 'novo') html = cadastro({});
    if (tela === 'editar') html = cadastro(await api('clientes/' + Number(periodo)));
    if (tela === 'ficha') html = await ficha(Number(periodo));
    if (tela === 'quitar') html = quitacao(await api('contasreceber/' + Number(periodo)));
    if (tela === 'venda') {
      if (periodo !== 'voltar' || !pedido) {
        const [cs, ps, ds] = await Promise.all([api('clientes'), api('produtos'), api('contasreceber')]);
        if (atual !== versao) return;
        pedido = criarPedido(cs.filter(c => c.ativo), ps.filter(p => p.ativo), ds, Number(periodo) || 0);
      }
      html = venda();
    }
    if (tela === 'pagamento') html = pagamento();
    if (tela === 'inicio') {
      const [r, contas, garrafas, resumoEntregas] = await Promise.all([api('relatorios/diario'), api('contasreceber'), api('emprestimos/resumo'), api('entregas/resumo').catch(e => { if (e.status === 401 || e.status === 403) throw e; return null })]);
      const qtd = garrafas.reduce((s, e) => s + e.saldo, 0);
      const pessoas = new Set(garrafas.map(e => e.clienteId)).size;
      html = saldo(r) + `<button class="acao" data-go="venda">＋ Nova venda</button>${atalhoEntregas(resumoEntregas)}<h2>Movimento de hoje</h2>${item('Total vendido', moeda(r.totalVendido))}${item('Recebido', moeda(r.totalRecebido))}${item('Despesas', moeda(r.totalDespesas))}
    <h2>A receber</h2>`+ ['Pix pendente', 'Fiado'].map((tipo, i) => {
        const total = somar(contas.filter(e => i ? e.tipoPendencia === 'Fiado' : e.tipoPendencia === 'PixPendente'));
        return `<button class="item" data-go="receber" data-periodo="${i ? 'Fiado' : 'PixPendente'}"><span class="ponto ${i ? 'fiado' : ''}">${tipo}</span><b>${moeda(total)}</b></button>`;
      }).join('') + `<button class="bloco" data-go="garrafoes">Garrafões emprestados ›<small>${qtd} ${qtd === 1 ? 'unidade' : 'unidades'} com ${pessoas} ${pessoas === 1 ? 'cliente' : 'clientes'}</small></button><button data-go="inicio">Atualizar resumo</button>`;
    }
    if (tela === 'garrafoes') {
      const historico = periodo === 'historico';
      const lista = await api('emprestimos' + (historico ? '?incluirEncerrados=true' : ''));
      html = listaGarrafas(lista, historico);
    }
    if (tela === 'devolver') {
      const registro = await api('emprestimos/' + Number(periodo));
      html = detalhesGarrafao(registro);
    }
    if (tela === 'receber') {
      const contas = await api('contasreceber');
      const lista = contas.filter(e => periodo === 'diario' || e.tipoPendencia === periodo);
      html = `<h1>A receber</h1><div class="abas">${abas(tela, periodo, { diario: 'Tudo', PixPendente: 'Pix pendente', Fiado: 'Fiado' })}</div>
    <h2>${moeda(somar(lista))}</h2>` + (lista.map(cobranca).join('') || 'Sem pendências.');
    }
    if (tela === 'estoque') {
      const [produtos, movimentos] = await Promise.all([api('produtos'), api('estoque')]);
      html = telaEstoque(produtos, movimentos, periodo);
    }
    if (tela === 'novaCompra') html = formCompra(await api('produtos'));
    if (tela === 'detalheCompra') html = detalheCompra(await api('estoque/' + Number(periodo)));
    if (tela === 'despesas') {
      const [inicio, fim] = periodo === 'diario' ? [hoje(), hoje()] : periodo.split(':');
      html = telaDespesas(await api('despesas?' + new URLSearchParams({ dataInicio: inicio, dataFim: fim })), inicio, fim);
    }
    if (tela === 'novaDespesa') html = formDespesa(await api('despesas/categorias'));
    if (tela === 'detalheDespesa') html = detalheDespesa(await api('despesas/' + Number(periodo)));
    if (tela === 'entregas') {
      const lista = await api('entregas');
      if (atual === versao) mostrarEntregas(lista, periodo === 'entregues');
      return;
    }
    if (tela === 'extrato') {
      const [inicio, fim] = periodo.split(':');
      const dados = await api('relatorios/extrato?' + new URLSearchParams({ inicio, fim }));
      if (atual === versao) mostrarExtrato(dados, inicio, fim);
      return;
    }
    if (tela === 'financeiro') {
      if (periodo === 'personalizado') { exibir(financeiro(null, periodo)); return; }
      const personalizado = periodo.startsWith('periodo:');
      const [, inicio, fim] = personalizado ? periodo.split(':') : [];
      const rota = personalizado ? 'periodo?' + new URLSearchParams({ dataInicio: inicio, dataFim: fim }) : periodo;
      const r = await api('relatorios/' + rota);
      html = financeiro(r, periodo);
    }
    if (atual === versao) exibir(html);
  } catch (e) {
    if (atual !== versao) return;
    if (e.status === 401) return login('Sua sessão terminou. Entre novamente.');
    if (e.status === 403) return login(e.message);
    aviso(e.message); exibir(`<button data-go="${tela}" data-periodo="${periodo}">Tentar novamente</button>`);
  }
}
function abas(tela, periodo, opcoes) {
  return Object.entries(opcoes).map(([k, n]) => `<button class="${periodo === k ? 'ativo' : ''}" data-go="${tela}" data-periodo="${k}">${n}</button>`).join('');
}
async function iniciar() {
  try {
    sessao = await api(auth + 'sessao');
    offline = false;
    if (!sessao.trocaObrigatoria) { await sincronizarLocal(); try { await atualizarLocal() } catch (e) { aviso(e.message) } }
    await abrir('inicio');
    anunciarTema();
  } catch (e) { if (e.semConexao && snapshotValido(local, local?.usuario)) { sessao = local.sessao; offline = true; await abrir('inicio') } else login(e.status === 401 ? '' : e.message) }
}
async function enviar(botao, acao, dados) {
  if (enviando) return;
  enviando = true; botao.disabled = true; aviso();
  try {
    if (acao !== 'login' && local?.usuario === sessao?.usuario && local?.fila?.length) throw Error('Sincronize os registros antes de sair ou alterar a senha.');
    await api(auth + acao, dados);
    if (acao !== 'login') descartarSnapshotLocal();
    if (acao === 'login') await iniciar();
    else login(acao === 'logout' ? 'Você saiu da conta.' : 'Senha alterada. Entre com a nova senha.', true);
  } catch (e) {
    if (e.status === 401 && acao !== 'login') login('Entre novamente.');
    else aviso(e.message);
  } finally { botao.disabled = false; enviando = false; window.scrollTo(0, 0) }
}
document.addEventListener('click', e => {
  const b = e.target.closest('button');
  if (!b || enviando) return;
  const d = b.dataset;
  if ('temaAlternar' in d) { alternarTema(); return; }
  if ('temaFechar' in d) { $('#novidadeTema')?.remove(); return; }
  if (d.ver) {
    const campo = document.getElementById(d.ver);
    campo.type = campo.type === 'password' ? 'text' : 'password';
    b.textContent = campo.type === 'text' ? 'Ocultar' : 'Mostrar';
    b.setAttribute('aria-label', b.textContent + ' ' + campo.labels[0].textContent);
  }
  if (d.go) {
    if (pedido?.linhas.some(l => l.q) && !(d.go === 'venda' && d.periodo === 'voltar') && !window.confirm('Sair e descartar esta venda em andamento?')) return;
    abrir(d.go, d.periodo);
  }
  if (d.confirmarEntrega) { confirmarEntrega(b, Number(d.confirmarEntrega)); return; }
  if (d.passo) ajustar(b);
  if (d.alterar) {
    const campo = $('#quantidadeDevolvida');
    campo.value = Math.max(1, Math.min(Number(campo.max), Number(campo.value) + Number(d.alterar)));
    atualizarSaldo(campo);
  }
  if (b.id === 'repetir') gravar(pendente);
  if (b.id === 'conferir') { const alvo = pendente?.devolucao, dia = pendente?.dia, compra = pendente?.compra; pendente = null; compra ? abrir('estoque') : dia ? abrir('despesas', dia + ':' + dia) : alvo ? abrir('devolver', String(alvo)) : abrir('inicio') }
  if (b.id === 'sincronizarAgora') { reconectar(true); return; }
  if (b.id === 'sair') enviar(b, 'logout', {});
});
document.addEventListener('submit', e => {
  e.preventDefault();
  const f = e.target;
  if (enviando) return;
  if (f.dataset.operacao) { processar(f); return }
  const dados = Object.fromEntries(new FormData(f));
  if (f.id === "exForm" || f.id === 'assistenteForm') return;
  if (f.id === 'filtroDespesas') {
    if (dados.inicio > dados.fim) return problema('Confira o período.');
    return abrir('despesas', dados.inicio + ':' + dados.fim);
  }
  if (f.id === 'filtroFinanceiro') {
    if (dados.inicio > dados.fim) return aviso('A data inicial não pode ser maior que a final.');
    return abrir('financeiro', 'periodo:' + dados.inicio + ':' + dados.fim);
  }
  if (f.id === 'entrar') {
    dados.usuario = dados.usuario.trim();
    return enviar(f.querySelector('.acao'), 'login', dados);
  }
  let erro = '';
  if (dados.novaSenha !== dados.confirmacaoNovaSenha) erro = 'As senhas não conferem.';
  else if (dados.senhaAtual === dados.novaSenha) erro = 'Escolha uma senha diferente da atual.';
  else if (dados.novaSenha.length < 15 || !/[A-Z]/.test(dados.novaSenha) || !/[a-z]/.test(dados.novaSenha) || !/[0-9]/.test(dados.novaSenha)) erro = 'Use 15 ou mais caracteres com maiúscula, minúscula e número.';
  if (erro) { aviso(erro); window.scrollTo(0, 0); return }
  enviar(f.querySelector('.acao'), 'alterar-senha', dados);
});
window.addEventListener('pageshow', e => { if (e.persisted) location.reload() });

let clientesVisiveis = [], pedido = null, pendente = null;
const escapar = s => seguro(s ?? '').replaceAll('"', '&quot;');
const textoBusca = s => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim();
const dataBR = s => s.slice(0, 10).split('-').reverse().join('/');
const instante = s => new Date(s).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short', timeZone: 'America/Fortaleza' });
const hoje = () => new Date().toLocaleDateString('sv-SE', { timeZone: 'America/Fortaleza' });
const voltar = (destino, valor = 'diario', info = '') => `<div class="cabeca"><button data-go="${destino}" data-periodo="${valor}">‹ Voltar</button><span>${info}</span></div>`;

function listar(busca) {
  const termo = textoBusca(busca), digitos = termo.replace(/\D/g, '');
  return clientesVisiveis.filter(c => textoBusca(c.nome).includes(termo) ||
    (digitos && c.telefone?.replace(/\D/g, '').includes(digitos)))
    .map(c => `<button class="item" data-go="ficha" data-periodo="${c.id}">
  <span>${seguro(c.nome)}<small>${seguro(c.telefone || '')}${c.saldo ? ' • ' + c.saldo + ' emprestado(s)' : ''}</small></span>
  <b>${c.valor ? moeda(c.valor) : 'Em dia'}</b></button>`).join('') || '<p class="dica">Nenhum cliente encontrado.</p>';
}
function cadastro(c) {
  return voltar(c.id ? 'ficha' : 'clientes', c.id || 'diario') + `<h1>${c.id ? 'Editar cliente' : 'Novo cliente'}</h1>
 <form data-operacao="cadastro" data-id="${c.id || 0}">
 ${[['nome', 'Nome ou apelido', 100], ['telefone', 'Telefone', 20], ['endereco', 'Endereço', 250], ['pontoReferencia', 'Ponto de referência', 250]].map(([k, n, t]) =>
    `<label for="${k}">${n}${k === 'nome' ? '' : ' (opcional)'}</label>
 <input name="${k}" id="${k}" maxlength="${t}" value="${escapar(c[k])}" ${k === 'nome' ? 'required' : k === 'telefone' ? 'type="tel"' : ''}>`).join('')}
 <button class="acao">Salvar cliente</button></form>`;
}
function cobranca(e) {
  const tipo = e.tipoPendencia === 'Fiado' ? 'Fiado' : 'Pix pendente';
  return `<button class="item" data-go="quitar" data-periodo="${e.id}"><span>${seguro(e.nomeCliente)}
 <small>${tipo}${e.dataVencimento ? ' • ' + (e.vencida ? 'venceu em ' : 'vence em ') + dataBR(e.dataVencimento) : ''}</small></span><b>${moeda(e.saldoPendente)}</b></button>`;
}
async function ficha(id) {
  const [c, dividas, emprestimos, vendas] = await Promise.all(['clientes/' + id, 'contasreceber?clienteId=' + id, 'emprestimos?clienteId=' + id, 'vendas?clienteId=' + id].map(r => api(r)));
  return voltar('clientes') + `<h1>${seguro(c.nome)}</h1>
 <details><summary>Dados de contato</summary>${[c.telefone, c.endereco, c.pontoReferencia].filter(Boolean).map(v => `<p>${seguro(v)}</p>`).join('') || 'Sem dados de contato.'}</details>
 <button data-go="editar" data-periodo="${id}">Editar cliente</button>
 <button class="acao" data-go="venda" data-periodo="${id}">＋ Nova venda</button>
 <h2>A receber</h2>${dividas.length ? '<small>Toque na conta para registrar a quitação.</small>' + dividas.map(cobranca).join('') : 'Em dia'}
 <h2>Garrafões emprestados</h2>${emprestimos.map(e => linhaGarrafao(e, true)).join('') || 'Nenhum empréstimo em aberto.'}
 <h2>Histórico de vendas</h2>${vendas.map(v => `<details><summary>${instante(v.dataVenda)} • ${moeda(v.valorTotal)}<small>${seguro(v.situacao)} • Venda #${v.id}</small></summary>
 ${v.itens.map(i => item(i.quantidade + ' × ' + i.nomeProduto, moeda(i.subtotal), i.modalidade === 'GarrafaoCompleto' ? 'Completo' : i.modalidade === 'Transferencia' ? 'Transferência' : i.modalidade)).join('')}
 <p>${situacaoEntrega(v)} • ${v.vaziosDevolvidos} vazio(s) recebido(s)</p>
 ${v.dataEntrega ? '<small>Entregue em ' + instante(v.dataEntrega) + ' por ' + escapar(v.entreguePor) + '</small>' : ''}
 ${v.registradoPor ? '<small>Venda por ' + seguro(v.registradoPor) + '</small>' : ''}
 ${v.dataPagamento ? `<p>${moeda(v.valorRecebido)} em ${seguro(v.formaPagamento)}<small>${instante(v.dataPagamento)} ${seguro(v.pagamentoRegistradoPor || '')}</small></p>` : ''}</details>`).join('') || 'Nenhuma venda registrada.'}`;
}
function quitacao(c) {
  if (c.saldoPendente <= 0) return voltar('receber') + '<h1>Conta já quitada</h1>';
  const pix = c.tipoPendencia === 'PixPendente';
  return voltar('ficha', c.clienteId) + `<h1>${pix ? 'Confirmar Pix' : 'Quitar fiado'}</h1><h2>${seguro(c.nomeCliente)}</h2>
 <small>Venda #${c.vendaId} • ${instante(c.dataVenda)}</small>
 <div class="total">Total devido <b>${moeda(c.saldoPendente)}</b></div>
 <form data-operacao="quitar" data-id="${c.vendaId}" data-cliente="${c.clienteId}" data-valor="${c.saldoPendente}">
 <label for="forma">Recebido em</label><select name="forma" id="forma" required>${pix ? '' : '<option value="">Escolha</option><option value="1">Dinheiro</option>'}<option value="2">Pix</option></select>
 <label for="quando">Data do recebimento</label><input id="quando" name="quando" type="date" required value="${hoje()}" max="${hoje()}">
 <div id="horaAnterior" hidden><label for="hora">Horário do recebimento em Fortaleza</label><input id="hora" name="hora" type="time" step="1" disabled></div>
 <label class="radio"><input type="checkbox" required>${pix ? 'Conferi o Pix no extrato.' : 'Confirmo o recebimento integral.'}</label>
 <button class="acao">Registrar quitação</button></form>`;
}

const modalidades = ['', 'Troca', 'Garrafão completo', 'Transferência'];
function criarPedido(clientes, produtos, dividas, cliente) {
  const linhas = [1, 2, 3].flatMap(m => produtos.map(p => ({
    produtoId: p.id, nome: p.nome, modalidade: m, q: 0, negociado: '', adicional: p.adicionalTransferencia,
    preco: m === 1 ? p.precoTroca : m === 2 ? p.precoCompleto : Math.round((p.precoTroca + p.adicionalTransferencia) * 100) / 100
  })));
  return { clientes, linhas, dividas, cliente, vazios: {}, entrega: 'sim', forma: '', vencimento: '' };
}
function centavos(l) {
  if (l.preco != null) return Math.round(l.preco * 100);
  const n = l.negociado.trim();
  return /^\d{1,10}([.,]\d{1,2})?$/.test(n) ? Math.round(Number(n.replace(',', '.')) * 100) : 0;
}
function total() {
  let soma = 0;
  for (const l of pedido.linhas.filter(l => l.q)) {
    if (!centavos(l)) return null;
    soma += l.q * centavos(l);
  }
  return soma / 100;
}
function contador(l, i, vazio = false) {
  const n = vazio ? pedido.vazios[l.produtoId] : l.q;
  const nome = escapar((vazio ? 'vazios de ' : modalidades[l.modalidade] + ' ') + l.nome);
  return `<div class="contador" data-indice="${i}" data-vazio="${vazio}">
 <button type="button" data-passo="-1" aria-label="Diminuir ${nome}">−</button>
 <output>${n}</output><button type="button" data-passo="1" aria-label="Aumentar ${nome}">+</button></div>`;
}
function venda() {
  if (!pedido.clientes.length) return voltar('inicio') + '<h1>Nova venda</h1>Cadastre o primeiro cliente para começar.<button class="acao" data-go="novo">Novo cliente</button>';
  return voltar('inicio', 'diario', '1 de 2') + `<h1>Nova venda</h1><form data-operacao="venda">
 <label for="cliente">Cliente</label><select id="cliente" name="cliente" required><option value="">Selecione o cliente</option>
 ${pedido.clientes.map(c => `<option value="${c.id}" ${c.id === pedido.cliente ? 'selected' : ''}>${seguro(c.nome)}${c.telefone ? ' • ' + seguro(c.telefone) : ' (#' + c.id + ')'}</option>`).join('')}</select>
 ${[1, 2, 3].map(m => `<h2>${modalidades[m]}</h2>${m === 3 ? '<small>Adicional incluído no preço por unidade. Use apenas recipientes adequados e dentro da validade.</small>' : ''}
 ${pedido.linhas.map((l, i) => l.modalidade !== m ? '' : `<div class="produto"><div><strong>${seguro(l.nome)}</strong>
 <small>${l.preco == null ? 'A combinar' : moeda(l.preco)}${m === 3 ? ' • inclui ' + moeda(l.adicional) : ''}</small></div>${contador(l, i)}</div>
 ${l.preco == null ? `<div id="valor${i}" ${l.q ? '' : 'hidden'}><label for="p${i}">Preço por unidade (R$)</label><input id="p${i}" inputmode="decimal" placeholder="0,00" data-preco="${i}" maxlength="13" value="${escapar(l.negociado)}"></div>` : ''}`).join('')}`).join('')}
 <div class="total">Total <b id="total" aria-live="polite">${moeda(total())}</b></div><button class="acao">Continuar</button></form>`;
}
function ajustar(b) {
  const grupo = b.parentElement, i = Number(grupo.dataset.indice), l = pedido.linhas[i], passo = Number(b.dataset.passo);
  if (grupo.dataset.vazio === 'true') {
    const n = Math.min(l.q, Math.max(0, pedido.vazios[l.produtoId] + passo));
    pedido.vazios[l.produtoId] = n;
    grupo.querySelector('output').textContent = n;
    $('#saldoVazios').textContent = resumoVazios();
  } else {
    l.q = Math.max(0, Math.min(9999, l.q + passo));
    if (l.modalidade === 1) delete pedido.vazios[l.produtoId];
    grupo.querySelector('output').textContent = l.q;
    if (l.preco == null) $('#valor' + i).hidden = !l.q;
    $('#total').textContent = total() == null ? 'Informe o preço' : moeda(total());
  }
}


const trocas = () => pedido.linhas.filter(l => l.modalidade === 1 && l.q);
function resumoVazios() {
  const falta = trocas().filter(l => l.q > pedido.vazios[l.produtoId]).map(l => (l.q - pedido.vazios[l.produtoId]) + ' ' + l.nome);
  return falta.length ? 'Empréstimo sem cobrança • ' + falta.join(', ') : 'Nenhum empréstimo nesta venda.';
}
function pagamento() {
  const c = pedido.clientes.find(c => c.id === pedido.cliente);
  const bloqueado = pedido.dividas.some(d => d.clienteId === c.id && d.tipoPendencia === 'Fiado');
  if (bloqueado && pedido.forma === 'fiado') pedido.forma = '';
  for (const l of trocas()) pedido.vazios[l.produtoId] ??= l.q;
  return voltar('venda', 'voltar', '2 de 2') + `<h1>Pagamento</h1><h2>${seguro(c.nome)}</h2>
 ${pedido.linhas.filter(l => l.q).map(l => item(l.q + ' × ' + l.nome, moeda(l.q * centavos(l) / 100), modalidades[l.modalidade])).join('')}
 <div class="total">Total <b>${moeda(total())}</b></div>
 <form data-operacao="pagamento">
 <fieldset><legend>Como vai receber a água?</legend><div class="opcoes">
 ${[['sim', 'Entrega'], ['nao', 'Retirada']].map(([k, v]) => `<label><input type="radio" name="entrega" value="${k}" ${pedido.entrega === k ? 'checked' : ''}>${v}</label>`).join('')}</div></fieldset>
 ${trocas().length ? `<h2>Vazios devolvidos</h2><small>Confira a quantidade recebida de cada marca.</small>
 ${trocas().map(l => `<div class="produto"><div>${seguro(l.nome)}<small>${l.q} em troca</small></div>${contador(l, pedido.linhas.indexOf(l), true)}</div>`).join('')}
 <p class="dica" id="saldoVazios" aria-live="polite">${seguro(resumoVazios())}</p>` : ''}
 <fieldset><legend>Como vai pagar?</legend>
 ${[['dinheiro', 'Dinheiro'], ['pix', 'Pix recebido'], ['pendente', 'Pix pendente'], ['fiado', 'Fiado']].map(([k, t]) => `<label class="radio"><input type="radio" required name="forma" value="${k}" ${pedido.forma === k ? 'checked' : ''} ${k === 'fiado' && bloqueado ? 'disabled' : ''}>${t}</label>`).join('')}
 ${bloqueado ? '<small>Quite o fiado anterior antes de registrar outro.</small>' : ''}</fieldset>
 <div id="prazo" ${pedido.forma === 'fiado' ? '' : 'hidden'}><label for="vencimento">Vencimento combinado</label><input id="vencimento" type="date" name="vencimento" min="${hoje()}" value="${pedido.vencimento}" ${pedido.forma === 'fiado' ? 'required' : 'disabled'}></div>
 <label class="radio" id="extrato" ${pedido.forma === 'pix' ? '' : 'hidden'}><input type="checkbox" ${pedido.forma === 'pix' ? 'required' : 'disabled'}>Conferi o Pix no extrato.</label>
 <button class="acao">Registrar venda • ${moeda(total())}</button></form>`;
}
document.addEventListener('input', e => {
  const t = e.target;
  if (t.id === 'quantidadeDevolvida') atualizarSaldo(t);
  if (t.id === 'busca') $('#lista').innerHTML = listar(t.value);
  if (t.dataset.preco != null) {
    pedido.linhas[Number(t.dataset.preco)].negociado = t.value;
    $('#total').textContent = total() == null ? 'Informe o preço' : moeda(total());
  }
});
document.addEventListener('change', e => {
  const t = e.target;
  if (t.id === 'quando') {
    const anterior = t.value !== hoje();
    $('#horaAnterior').hidden = $('#hora').disabled = !anterior;
    $('#hora').required = anterior;
  }
  if (t.form?.dataset.operacao !== 'pagamento') return;
  pedido[t.name || 'conferido'] = t.value;
  if (t.name === 'forma') {
    for (const [id, k] of [['prazo', 'fiado'], ['extrato', 'pix']]) {
      const campo = $('#' + id), input = campo.querySelector('input');
      campo.hidden = input.disabled = t.value !== k;
      input.required = !campo.hidden;
      if (input.type === 'checkbox') input.checked = false;
    }
  }
});
function montarVenda(d) {
  const vazios = trocas().map(l => ({ produtoId: l.produtoId, quantidade: pedido.vazios[l.produtoId] }));
  const dados = {
    idSincronizacao: crypto.randomUUID(), clienteId: pedido.cliente, entrega: d.entrega === 'sim',
    vaziosDevolvidos: vazios.reduce((s, v) => s + v.quantidade, 0),
    itens: pedido.linhas.filter(l => l.q).map(l => ({
      produtoId: l.produtoId, modalidade: l.modalidade, quantidade: l.q,
      precoUnitarioEsperado: centavos(l) / 100,
      ...(l.preco == null ? { precoNegociado: centavos(l) / 100 } : {})
    }))
  };
  if (vazios.length > 1) dados.vaziosPorProduto = vazios;
  if (d.forma === 'fiado' || d.forma === 'pendente') {
    dados.tipoPendencia = d.forma === 'fiado' ? 1 : 2;
    if (d.forma === 'fiado') dados.dataVencimento = d.vencimento;
  } else dados.formaPagamento = d.forma === 'dinheiro' ? 1 : 2;
  return dados;
}
function problema(m) { aviso(m); window.scrollTo(0, 0) }
function processar(f) {
  const d = Object.fromEntries(new FormData(f));
  const op = f.dataset.operacao, id = Number(f.dataset.id);
  if (op === 'compra') {
    const quantidade = Number(d.quantidade), custoUnitario = Number(d.custo);
    if (!Number(d.produto) || !Number.isInteger(quantidade) || quantidade < 1 || quantidade > 2147483647 || !Number.isFinite(custoUnitario) || custoUnitario <= 0 || Math.abs(custoUnitario * 100 - Math.round(custoUnitario * 100)) > 0.0001 || quantidade * custoUnitario > 9999999999.99 || !d.data || d.data > hoje()) return problema('Confira os dados da compra.');
    const dados = { idSincronizacao: crypto.randomUUID(), produtoId: Number(d.produto), quantidade, custoUnitario, dataMovimentacao: d.data === hoje() ? new Date().toISOString() : d.data + 'T12:00:00-03:00' };
    return gravar({ rota: 'estoque/entradas', dados, compra: true, mensagem: 'Compra registrada.' });
  }
  if (op === 'despesa') {
    const valor = Number(d.valor);
    if (!Number.isFinite(valor) || valor <= 0 || valor > 9999999999.99 || Math.abs(valor * 100 - Math.round(valor * 100)) > 0.0001) return problema('Confira o valor.');
    if (!Number(d.categoria) || !d.data || d.data > hoje()) return problema('Confira a categoria e a data.');
    const dados = { idSincronizacao: crypto.randomUUID(), categoriaDespesaId: Number(d.categoria), descricao: d.descricao.trim() || null, valor, dataDespesa: d.data === hoje() ? new Date().toISOString() : d.data + 'T12:00:00-03:00' };
    return gravar({ rota: 'despesas', dados, dia: d.data, despesa: true, mensagem: 'Despesa registrada.' });
  }
  if (op === 'devolucao') {
    const quantidade = Number(d.quantidade);
    if (!Number.isInteger(quantidade) || quantidade < 1 || quantidade > Number(f.dataset.saldo))
      return problema('Confira a quantidade devolvida.');
    const dados = {
      idSincronizacao: crypto.randomUUID(), emprestimoIdSincronizacao: f.dataset.chave,
      clienteId: Number(f.dataset.cliente), produtoId: Number(f.dataset.produto),
      quantidade, saldoEsperado: Number(f.dataset.saldo), dataDevolucao: new Date().toISOString()
    };
    return gravar({ rota: 'sincronizacao/emprestimos/devolucoes', dados, devolucao: id });
  }
  if (op === 'cadastro') {
    for (const k of Object.keys(d)) d[k] = d[k].trim();
    if (!d.nome) return problema('Preencha o nome ou apelido.');
    if (!id) d.idSincronizacao = crypto.randomUUID();
    return gravar({ rota: id ? 'clientes/' + id : 'clientes', metodo: id ? 'PUT' : 'POST', dados: d, mensagem: 'Cliente salvo.' });
  }
  if (op === 'venda') {
    if (total() == null) return problema('Confira o preço combinado. Use até duas casas decimais.');
    if (!total()) return problema('Selecione pelo menos um garrafão.');
    if (total() > 9999999999.99) return problema('Confira as quantidades e os preços.');
    if (pedido.cliente !== Number(d.cliente)) {
      pedido.forma = ''; pedido.vazios = {}; pedido.vencimento = '';
    }
    pedido.cliente = Number(d.cliente);
    return abrir('pagamento');
  }
  if (op === 'pagamento') {
    return gravar({ rota: 'vendas', dados: montarVenda(d), cliente: pedido.cliente, mensagem: 'Venda registrada • ' + moeda(total()) });
  }
  if (op === 'quitar') {
    const dados = { idSincronizacao: crypto.randomUUID(), formaPagamento: Number(d.forma), valor: Number(f.dataset.valor) };
    if (d.quando !== hoje()) {
      if (!d.hora) return problema('Confira a data e o horário do pagamento.');
      dados.dataPagamento = d.quando + 'T' + d.hora + (d.hora.length === 5 ? ':00' : '') + '-03:00';
    }
    return gravar({ rota: 'contasreceber/venda/' + id + '/pagamentos', cliente: Number(f.dataset.cliente), dados, mensagem: 'Pagamento registrado.' });
  }
}
// Em caso de falha de rede, reutiliza exatamente a requisição anterior.
async function gravar(op) {
  if (!op || enviando) return;
  enviando = true;
  aviso();
  const botao = $('form .acao') || $('#repetir');
  if (botao) botao.disabled = true;
  main.inert = true;
  try {
    if (op.rota === 'vendas' || op.rota.startsWith('contasreceber/venda/')) {
      if (!offline && !local?.fila?.length) { try { await atualizarLocal() } catch (e) { if (!e.semConexao) throw e; offline = true; } }
      await registrarLocal(op); return;
    }
    if (offline) throw Object.assign(Error('Esta operação exige conexão.'), { status: 400 });
    const atual = await api(auth + 'sessao');
    if (atual.usuario !== sessao.usuario || atual.trocaObrigatoria) return login('A sessão mudou. Entre novamente.');
    const resultado = await api(op.rota, op.dados, op.metodo);
    pendente = null;
    try { await atualizarLocal() } catch { }
    if (op.devolucao) {
      const restante = resultado.emprestimo.saldo;
      await abrir('devolver', String(op.devolucao));
      if (sessao) {
        const msg = (resultado.jaExistia ? 'Devolução já registrada.' : 'Devolução registrada.') +
          (restante ? ' Saldo após a operação • ' + unidades(restante) : ' Empréstimo encerrado.');
        if ($('#aviso').hidden) aviso(msg, true);
        else aviso(msg + ' Atualize para consultar o histórico.');
      }
      return;
    }
    if (op.compra) { await abrir('estoque', 'compras'); if (sessao && $('#aviso').hidden) aviso(op.mensagem, true); return; }
    if (op.despesa) { await abrir('despesas', op.dia + ':' + op.dia); if (sessao && $('#aviso').hidden) aviso(op.mensagem, true); return; }
    const id = op.cliente || resultado.id;
    await abrir('ficha', String(id));
    if (sessao && $('#aviso').hidden) aviso(op.mensagem, true);
  } catch (e) {
    if (e.status === 401 || e.status === 403) return login('Sua sessão terminou. Entre novamente.');
    if (op.devolucao && e.status === 409) {
      pendente = null;
      exibir('<h1>Confira o empréstimo</h1><p>' + seguro(e.message) + '</p><button class="acao" data-go="devolver" data-periodo="' + op.devolucao + '">Consultar saldo atualizado</button>');
      window.scrollTo(0, 0);
      return;
    }
    if (!e.status || e.status >= 500) {
      pendente = op;
      exibir('<h1>Sem confirmação</h1><p>A operação pode ter sido gravada. Confira o histórico antes de lançar novamente ou reenvie a mesma solicitação.</p><button class="acao" id="repetir">Reenviar com segurança</button><button class="suave" id="conferir">Conferir registros</button>');
      window.scrollTo(0, 0);
    } else problema(e.message);
  } finally {
    main.inert = false;
    if (botao) botao.disabled = false;
    enviando = false;
  }
}

// Cada botão aponta para um empréstimo, inclusive quando há vários da mesma marca.
const unidades = n => n === 1 ? '1 garrafão' : n + ' garrafões';
function linhaGarrafao(e, ficha = false) {
  const data = e.dataEmprestimo ? dataBR(e.dataEmprestimo) : 'Data desconhecida';
  const dias = e.diasEmprestado;
  const tempo = dias == null ? '' : dias === 0 ? ' • hoje' : dias === 1 ? ' • ontem' : ' • há ' + dias + ' dias';
  return `<button type="button" class="item garrafa" data-go="devolver" data-periodo="${e.id}">
 <span><strong>${seguro(ficha ? e.nomeProduto : e.nomeCliente)}</strong>
 <small>${ficha ? '' : seguro(e.nomeProduto) + ' • '}${e.saldo ? unidades(e.saldo) : 'Encerrado'}</small>
 <small>${data}${tempo} • #${e.id}</small></span>
 <b>${e.saldo ? 'Devolver' : 'Ver histórico'}</b></button>`;
}
function listaGarrafas(lista, historico) {
  const registros = lista.filter(e => historico ? e.devolucoes.length > 0 : e.saldo > 0);
  if (historico) registros.sort((a, b) => b.devolucoes.at(-1).dataDevolucao.localeCompare(a.devolucoes.at(-1).dataDevolucao));
  const total = registros.reduce((n, e) => n + e.saldo, 0);
  return voltar('inicio') + `<h1>Garrafões emprestados</h1>
 <div class="abas">${abas('garrafoes', historico ? 'historico' : 'diario', { diario: 'Em aberto', historico: 'Histórico' })}</div>
 ${historico ? '<small>Empréstimos com devoluções parciais ou completas.</small>' : total ? '<strong>' + unidades(total) + ' para recolher</strong>' : ''}
 ${registros.map(e => linhaGarrafao(e)).join('') || '<p class="dica">' + (historico ? 'Nenhuma devolução registrada.' : 'Nenhum garrafão pendente.') + '</p>'}`;
}
function detalhesGarrafao(e) {
  const data = e.dataEmprestimo ? dataBR(e.dataEmprestimo) : 'Sem data';
  const origem = e.vendaId ? 'Venda #' + e.vendaId : 'Anotação #' + e.id;
  const historico = [...e.devolucoes].reverse().map(d => item(instante(d.dataDevolucao), unidades(d.quantidade), d.registradoPor ? 'Por ' + d.registradoPor : '')).join('');
  return voltar('garrafoes', e.saldo ? 'diario' : 'historico', 'Empréstimo #' + e.id) + `<h1>${seguro(e.nomeCliente)}</h1>
 <div class="resumo-garrafa"><small>${origem} • ${data}</small>
 <strong>${seguro(e.nomeProduto)}</strong>${unidades(e.saldo)} em aberto</div>
 ${item('Emprestados', String(e.quantidade))}${item('Já devolvidos', String(e.quantidade - e.saldo))}
 ${e.saldo > 0 ? `<form data-operacao="devolucao" data-id="${e.id}" data-chave="${escapar(e.idSincronizacao)}" data-cliente="${e.clienteId}" data-produto="${e.produtoId}" data-saldo="${e.saldo}">
 <label for="quantidadeDevolvida">Quantos foram recolhidos agora?</label>
 <div class="devolver-qtd">
 <button type="button" data-alterar="-1" aria-label="Diminuir quantidade" disabled>−</button>
 <input id="quantidadeDevolvida" name="quantidade" type="number" inputmode="numeric" min="1" max="${e.saldo}" step="1" value="1" required>
 <button type="button" data-alterar="1" aria-label="Aumentar quantidade" ${e.saldo === 1 ? 'disabled' : ''}>+</button>
 </div>
 <p class="dica" id="saldoRestante" aria-live="polite">${previaSaldo(e.saldo - 1)}</p>
 <small>Esta devolução não altera o caixa nem o fiado.</small>
 <label class="radio"><input name="confirmado" type="checkbox" required>Confirmo que recolhi a quantidade indicada.</label>
 <button class="acao">Registrar devolução</button></form>`: '<p class="devolvido">Empréstimo encerrado</p>'}
 <h2>Histórico de devoluções</h2>${historico || '<p class="muted">Nenhuma devolução registrada.</p>'}
 <button class="suave" data-go="ficha" data-periodo="${e.clienteId}">Ver ficha do cliente</button>`;
}
function previaSaldo(n) {
  return n === 0 ? 'Com esta devolução, o empréstimo será encerrado.' : 'Ainda para recolher • ' + unidades(n);
}
function atualizarSaldo(campo) {
  const n = Number(campo.value), max = Number(campo.max);
  $('#saldoRestante').textContent = campo.validity.valid ? previaSaldo(max - n) : 'Informe uma quantidade inteira de 1 a ' + max + '.';
  campo.form.elements.confirmado.checked = false;
  $('[data-alterar="-1"]').disabled = n <= 1;
  $('[data-alterar="1"]').disabled = n >= max;
}
// Dados locais de um único usuário, sem senha ou token.
const chaveLocal = 'simon-offline-v1';
let local = null, sincronizando = false, offline = false;
// A fila é distinta do snapshot: expirar a sessão nunca apaga operações.
function minimizarDadosOffline(dados, produtos = dados?.produtos ?? []) {
  const escolher = (obj, campos) => Object.fromEntries(campos.map(k => [k, obj[k]]));
  return {
    clientes: (dados?.clientes ?? []).map(c => ({id: c.id, nome: c.nome})),
    produtos: produtos.map(p => escolher(p, ['id','nome','ativo','precoTroca','precoCompleto','adicionalTransferencia'])),
    contasReceber: (dados?.contasReceber ?? []).map(c => escolher(c, ['id','vendaId','vendaIdSincronizacao','clienteId','nomeCliente','tipoPendencia','dataVenda','dataVencimento','saldoPendente','vencida']))
  };
}
function snapshotValido(copia, usuario, agora = Date.now()) {
  const expira = Date.parse(copia?.sessao?.expiraEm ?? '');
  return Boolean(usuario && copia?.usuario === usuario && copia.sessao?.usuario === usuario &&
    !copia.sessao.trocaObrigatoria && copia.dados && Number.isFinite(expira) &&
    Number.isFinite(copia.quando) && copia.quando <= agora && agora < expira && agora - copia.quando < 28800000);
}
function apenasFila(copia) {
  return copia?.fila?.length ? {usuario: copia.usuario, fila: copia.fila, erro: copia.erro ?? ''} : null;
}
function revisarCache(copia) {
  if (!snapshotValido(copia, copia?.usuario)) return apenasFila(copia);
  return {...copia, dados: minimizarDadosOffline(copia.dados)};
}
try {
  local = revisarCache(JSON.parse(localStorage.getItem(chaveLocal)));
  if (local) localStorage.setItem(chaveLocal, JSON.stringify(local));
  else localStorage.removeItem(chaveLocal);
} catch { /* falha de armazenamento: não apagar a fila original */ }
function salvarLocal(novo) { localStorage.setItem(chaveLocal, JSON.stringify(novo)); local = novo; estadoLocal() }
function descartarSnapshotLocal() {
  const fila = apenasFila(local);
  local = fila;
  try {
    if (fila) localStorage.setItem(chaveLocal, JSON.stringify(fila));
    else localStorage.removeItem(chaveLocal);
  } catch { /* não tentar excluir registros que ainda não foram enviados */ }
}
function estadoLocal() {
  const el = $('#estadoOffline'); if (!el) return;
  const propria = local?.usuario === sessao?.usuario ? local : null;
  const n = propria?.fila?.length || 0;
  el.hidden = !sessao || (!offline && !n && !propria?.erro);
  el.textContent = (offline ? 'Sem conexão. ' : '') + (n ? n + ' lançamento(s) aguardando envio. ' : '') + (propria?.erro || '');
}
async function atualizarLocal() {
  if (!sessao || sessao.trocaObrigatoria) return;
  if (local?.fila?.length && local.usuario !== sessao.usuario) throw Error('Este aparelho contém registros locais aguardando sincronização pela conta original.');
  const atual = sessao;
  const [dados, produtos] = await Promise.all([api('sincronizacao/dados'), api('produtos')]);
  if (sessao !== atual) return;
  const novo = { usuario: atual.usuario, sessao: atual, quando: Date.now(), dados: minimizarDadosOffline(dados, produtos), fila: local?.usuario === atual.usuario ? local.fila ?? [] : [] };
  if (!snapshotValido(novo, atual.usuario)) {
    descartarSnapshotLocal();
    throw Error('A sessão precisa ser renovada antes de preparar os dados offline.');
  }
  salvarLocal(novo);
}
function contasLocais() {
  const contas = local.dados.contasReceber.map(c => ({ ...c }));
  for (const op of local.fila) {
    if (op.rota === 'sincronizacao/vendas' && op.dados.tipoPendencia) {
      const d = op.dados, valor = d.itens.reduce((a, i) => a + Math.round(i.precoUnitarioEsperado * 100) * i.quantidade, 0) / 100;
      contas.push({ id: -1, vendaId: -1, vendaIdSincronizacao: d.idSincronizacao, clienteId: d.clienteId, nomeCliente: local.dados.clientes.find(c => c.id === d.clienteId)?.nome || '', tipoPendencia: d.tipoPendencia === 1 ? 'Fiado' : 'PixPendente', saldoPendente: valor, dataVenda: d.dataVenda, dataVencimento: d.dataVencimento });
    } else if (op.rota.endsWith('/pagamentos')) {
      const c = contas.find(c => op.rota.includes(c.vendaIdSincronizacao)); if (c) c.saldoPendente = 0;
    }
  }
  return contas.filter(c => c.saldoPendente > 0);
}
async function sincronizarLocal() {
  if (sincronizando || !sessao || !local?.fila?.length || local.usuario !== sessao.usuario) return;
  sincronizando = true;
  try {
    const atual = await api(auth + 'sessao');
    if (atual.usuario !== local.usuario || atual.trocaObrigatoria) throw Error('Entre novamente com a conta original para sincronizar.');
    while (local.fila.length) {
      const op = local.fila[0]; await api(op.rota, op.dados);
      salvarLocal({ ...local, fila: local.fila.slice(1), erro: '' });
    }
    offline = false; await atualizarLocal();
  } catch (e) { offline = Boolean(e.semConexao); if (e.status === 401 || e.status === 403) { login('Entre novamente para sincronizar. Registros locais preservados.'); return; } salvarLocal({ ...local, erro: e.status ? 'Envio interrompido: ' + e.message : 'Conexão indisponível. Registros preservados.' }); }
  finally { sincronizando = false; estadoLocal() }
}
async function registrarLocal(op) {
  if (!sessao || !snapshotValido(local, sessao.usuario)) throw Error('Conecte-se e entre novamente para preparar os dados locais.');
  if (op.rota === 'vendas') { op.rota = 'sincronizacao/vendas'; op.dados.dataVenda = new Date().toISOString(); }
  else {
    const id = Number(op.rota.split('/')[2]); const c = contasLocais().find(c => c.vendaId === id);
    if (!c) throw Error('Conta não disponível na cópia local. Atualize os dados com internet.');
    op.rota = 'sincronizacao/vendas/' + c.vendaIdSincronizacao + '/pagamentos'; op.dados.dataPagamento ??= new Date().toISOString();
  }
  salvarLocal({ ...local, fila: [...local.fila, op] });
  await sincronizarLocal();
  pedido = null; if (!sessao) return; await abrir('inicio');
  if (!sessao) return;
  aviso(local?.fila?.length ? 'Registro salvo neste aparelho. Aguarda sincronização.' : op.mensagem, !local?.fila?.length);
}
window.addEventListener('offline', () => { offline = true; estadoLocal() });
async function reconectar(manual = false) {
  if (offline && sessao && !snapshotValido(local, sessao.usuario)) { login('Sessão offline expirada. Registros pendentes preservados.'); return; }
  if (reconectando || sincronizando || enviando || !sessao || sessao.trocaObrigatoria) return;
  if (!manual && !offline && !local?.fila?.length) return;
  // Não repetir automaticamente erros de negócio; preservar a fila para revisão.
  if (!manual && !offline && local?.erro?.startsWith('Envio interrompido:')) return;
  reconectando = true;
  const anterior = versao, usuario = sessao.usuario, estavaOffline = offline;
  try {
    const atual = await api(auth + 'sessao');
    if (!sessao || sessao.usuario !== usuario) return;
    if (atual.usuario !== usuario || atual.trocaObrigatoria) { login('Entre novamente com a conta original. Registros locais preservados.'); return; }
    sessao = atual; offline = false;
    if (local?.fila?.length) await sincronizarLocal();
    else await atualizarLocal();
    if (!offline && anterior === versao && !enviando && (telaAtual === 'inicio' || telaAtual === 'mais') && (estavaOffline || manual)) await abrir(telaAtual);
  } catch (e) {
    if (e.status === 401 || e.status === 403) { login('Entre novamente para sincronizar. Registros locais preservados.'); return; }
    if (!e.status) offline = true;
    if (manual) aviso(e.message);
  } finally { reconectando = false; estadoLocal() }
}
window.addEventListener('online', () => reconectar());
window.addEventListener('focus', () => reconectar());
setInterval(() => {
  if (local?.dados && !snapshotValido(local, local.usuario)) descartarSnapshotLocal();
  if (offline && sessao && !snapshotValido(local, sessao.usuario)) login('Sessão offline expirada. Registros pendentes preservados.');
  else reconectar();
}, 10000);
if ('serviceWorker' in navigator) navigator.serviceWorker.register('/sw.js').catch(() => { });
iniciar();

function financeiro(r, periodo) {
  const personalizado = periodo === 'personalizado' || periodo.startsWith('periodo:');
  const linha = (nome, valor) => item(nome, moeda(valor));
  const cab = `<div class="ex-topo"><h1>Financeiro</h1><button class="ex-botao" data-go="extrato" data-periodo="${escapar(r?.dataInicio || hoje())}:${escapar(r?.dataFim || hoje())}">${icone('recibo')}Extrato geral</button></div><div class="abas">${abas('financeiro', personalizado ? 'personalizado' : periodo, { diario: 'Hoje', semanal: 'Semana', mensal: 'Mês', personalizado: 'Período' })}</div>`;
  const filtro = personalizado ? `<form id="filtroFinanceiro"><div class="datas-fin"><div><label for="inicioFin">De</label><input type="date" id="inicioFin" name="inicio" required value="${escapar(r?.dataInicio || hoje())}"></div><div><label for="fimFin">Até</label><input type="date" id="fimFin" name="fim" required value="${escapar(r?.dataFim || hoje())}"></div></div><button class="acao">Consultar período</button></form>` : '';
  if (!r) return cab + filtro;
  return cab + filtro + `<small class="periodo-fin">${dataBR(r.dataInicio)} até ${dataBR(r.dataFim)}</small>
 <div class="saldo">Saldo de caixa<strong>${moeda(r.saldoCaixa)}</strong><small>Recebimentos menos despesas</small></div>
 <h2>Vendas</h2>${linha('Total vendido', r.totalVendido)}${item('Vendas realizadas', r.quantidadeVendas)}${item('Garrafões vendidos', r.garrafoesVendidos)}
 <h2>Recebimentos</h2>${linha('Dinheiro', r.totalDinheiro)}${linha('Pix', r.totalPix)}${linha('Total recebido', r.totalRecebido)}
 <h2>Despesas</h2>${linha('Compra de água', r.totalCompraAgua)}${linha('Outras despesas', r.totalOutrasDespesas)}${linha('Total de despesas', r.totalDespesas)}<button class="suave" data-go="despesas" data-periodo="${escapar(r.dataInicio)}:${escapar(r.dataFim)}">Ver despesas</button>
 <h2>Resultado das vendas</h2>${linha('Custo dos produtos vendidos (PEPS)', r.custoProdutosVendidos)}${linha('Lucro bruto', r.lucroBruto)}${linha('Lucro estimado', r.lucroEstimado)}
 <small>Lucro estimado: lucro bruto menos outras despesas. Compras de água não são descontadas novamente.</small>
 ${r.lucroEstimado == null ? '<p class="dica">Existem vendas sem custo registrado. O lucro ainda não pode ser calculado com segurança.</p>' : ''}
 <h2>Pendências até o fim do período</h2>${linha('Pix pendente', r.totalPixPendente)}${linha('Fiado', r.totalFiadoPendente)}${linha('Total pendente', r.totalPendente)}`;
}

function telaDespesas(lista, inicio, fim) {
  return voltar('mais') + `<h1>Despesas</h1><button class="acao" data-go="novaDespesa">+ Nova despesa</button><form id="filtroDespesas"><div class="datas-fin"><div><label for="inicioDesp">De</label><input type="date" id="inicioDesp" name="inicio" required value="${escapar(inicio)}"></div><div><label for="fimDesp">Até</label><input type="date" id="fimDesp" name="fim" required value="${escapar(fim)}"></div></div><button class="suave">Consultar período</button></form><div class="saldo">Total de despesas<strong>${moeda(lista.reduce((s, d) => s + d.valor, 0))}</strong></div>${lista.map(d => `<button class="item" data-go="detalheDespesa" data-periodo="${d.id}"><span>${seguro(d.nomeCategoria)}<small>${seguro(d.descricao || '')} • ${seguro(instante(d.dataDespesa))}</small></span><b>${moeda(d.valor)}</b></button>`).join('') || '<p class="dica">Nenhuma despesa neste período.</p>'}`;
}
function formDespesa(categorias) {
  const lista = categorias.filter(c => textoBusca(c.nome) !== 'compra de agua');
  return voltar('despesas') + `<h1>Nova despesa</h1><p class="dica">Compras de água são registradas pela entrada de estoque.</p><form data-operacao="despesa"><label for="categoria">Categoria</label><select id="categoria" name="categoria" required><option value="">Selecione</option>${lista.map(c => `<option value="${c.id}">${seguro(c.nome)}</option>`).join('')}</select><label for="descricao">Descrição (opcional)</label><input id="descricao" name="descricao" maxlength="200"><label for="valor">Valor (R$)</label><input id="valor" name="valor" type="number" inputmode="decimal" min="0.01" max="9999999999.99" step="0.01" required><label for="data">Data</label><input id="data" name="data" type="date" value="${hoje()}" max="${hoje()}" required><button class="acao">Registrar despesa</button></form>`;
}
function detalheDespesa(d) {
  return voltar('despesas') + `<h1>Detalhes da despesa</h1><div class="saldo">${seguro(d.nomeCategoria)}<strong>${moeda(d.valor)}</strong></div>${item('Descrição', d.descricao || 'Não informada')}${item('Data', instante(d.dataDespesa))}${item('Registrado por', d.registradoPor || 'Não informado')}`;
}

function telaEstoque(produtos, movimentos, periodo) {
  const compras = movimentos.filter(m => m.tipo === 'Entrada').sort((a, b) => new Date(b.dataMovimentacao) - new Date(a.dataMovimentacao) || b.id - a.id);
  const lista = produtos.filter(p => p.ativo && p.controlaEstoque);
  return voltar('mais') + `<h1>Estoque e compras</h1><button class="acao" data-go="novaCompra">+ Nova compra</button><div class="abas abas-estoque">${abas('estoque', periodo === 'compras' ? 'compras' : 'diario', { diario: 'Estoque atual', compras: 'Histórico de compras' })}</div>` + (periodo === 'compras' ? `<h2>Compras registradas</h2>${compras.map(m => `<button class="item" data-go="detalheCompra" data-periodo="${m.id}"><span>${seguro(m.nomeProduto)}<small>${unidades(m.quantidade)} • ${seguro(instante(m.dataMovimentacao))}</small></span><b>${moeda(m.custoTotal)}</b></button>`).join('') || '<p class="dica">Nenhuma compra registrada.</p>'}` : `<h2>Garrafões disponíveis</h2>${lista.map(p => { const saldo = movimentos.filter(m => m.produtoId === p.id).reduce((s, m) => s + (m.tipo === 'Entrada' ? m.quantidade : m.tipo === 'Saida' ? -m.quantidade : 0), 0); return item(p.nome, unidades(saldo)) }).join('') || '<p class="dica">Nenhum produto com estoque.</p>'}<p class="dica">Saldo calculado pelas entradas e saídas registradas.</p>`);
}
function formCompra(produtos) {
  const lista = produtos.filter(p => p.ativo && p.controlaEstoque);
  return voltar('estoque') + `<h1>Nova compra</h1><form data-operacao="compra"><label for="produtoCompra">Marca</label><select id="produtoCompra" name="produto" required><option value="">Selecione</option>${lista.map(p => `<option value="${p.id}">${seguro(p.nome)}</option>`).join('')}</select><label for="qCompra">Quantidade</label><input id="qCompra" name="quantidade" type="number" inputmode="numeric" min="1" max="2147483647" step="1" required><label for="cCompra">Custo por unidade (R$)</label><input id="cCompra" name="custo" type="number" inputmode="decimal" min="0.01" max="9999999999.99" step="0.01" required><label for="dataCompra">Data</label><input id="dataCompra" name="data" type="date" value="${hoje()}" max="${hoje()}" required><div class="saldo">Total da compra<strong id="totalCompra">R$ 0,00</strong></div><p class="dica">A compra gera uma despesa automaticamente.</p><button class="acao">Registrar compra</button></form>`;
}
function detalheCompra(m) { return voltar('estoque', 'compras') + `<h1>Detalhes da compra</h1><div class="saldo">${seguro(m.nomeProduto)}<strong>${moeda(m.custoTotal)}</strong></div>${item('Quantidade', unidades(m.quantidade))}${item('Custo unitário', moeda(m.custoUnitario))}${item('Data', instante(m.dataMovimentacao))}${item('Registrado por', m.registradoPor || 'Não informado')}`; }
document.addEventListener('input', e => { if (!['qCompra', 'cCompra'].includes(e.target.id)) return; const n = Number($('#qCompra').value) * Number($('#cCompra').value); $('#totalCompra').textContent = moeda(Number.isFinite(n) ? n : 0); });

// Extrato geral. Os valores para somas e filtros ficam em centavos.
function movimentosExtrato({ vendas, pagamentos, despesas }) {
  const movimentos = [], agrupados = new Map();
  const pendencia = t => t === 'Fiado' ? 'Fiado' : 'Pix pendente';
  const forma = p => p.forma === 'Pix' ? 'Pix recebido' : 'Dinheiro';
  function adicionar(r, classe, tipo, grupo, descricao, origem) {
    movimentos.push({
      ...r, classe, tipo, grupo, descricao, origem,
      centavos: Math.round(r.valor * 100), dia: r.data.slice(0, 10)
    });
  }
  for (const p of pagamentos) {
    if (!agrupados.has(p.vendaId)) agrupados.set(p.vendaId, []);
    agrupados.get(p.vendaId).push(p);
  }
  const unidos = new Set();
  for (const v of vendas) {
    const detalhes = v.itens.map(i => i.quantidade + ' ' + i.nome +
      (i.modalidade === 'GarrafaoCompleto' ? ' (completo)' : i.modalidade === 'Transferencia' ? ' (transferência)' : '')).join(', ');
    const lista = agrupados.get(v.id) || [], p = lista[0];
    if (!v.tipo && lista.length === 1 && p.data === v.data && p.valor === v.valor) {
      unidos.add(p.id);
      adicionar(v, 'entrada', forma(p), 'Vendas', detalhes, 'Venda #' + v.id);
    } else {
      adicionar(v, 'espera', v.tipo ? pendencia(v.tipo) : 'Venda', 'Vendas', detalhes, 'Venda #' + v.id + ' · Sem entrada neste lançamento');
    }
  }
  for (const p of pagamentos) {
    if (!unidos.has(p.id)) adicionar(p, 'entrada', forma(p), 'Quitações',
      p.tipo ? 'Quitação de ' + pendencia(p.tipo).toLowerCase().replace('pix', 'Pix') : 'Recebimento',
      'Pagamento #' + p.id + ' · Venda #' + p.vendaId);
  }
  for (const d of despesas) adicionar(d, 'saida', 'Despesa', 'Despesas', d.descricao || 'Despesa', 'Despesa #' + d.id);
  return movimentos.sort((a, b) => Date.parse(b.data) - Date.parse(a.data) || b.id - a.id);
}

function mostrarExtrato(dados, inicio, fim) {
  const linhas = movimentosExtrato(dados);
  const modos = { todas: 'Todas', entregas: 'Entregas', retiradas: 'Retiradas' };
  let modo = 'todas';
  const tipos = ['Todos os tipos', 'Vendas', 'Dinheiro', 'Pix recebido', 'Fiado', 'Pix pendente', 'Quitações', 'Despesas'];
  const dataLocal = new Intl.DateTimeFormat('sv-SE', { timeZone: 'America/Fortaleza' });
  const horaLocal = new Intl.DateTimeFormat('pt-BR', { timeZone: 'America/Fortaleza', hour: '2-digit', minute: '2-digit' });
  for (const m of linhas) {
    const data = new Date(m.data);
    m.dia = dataLocal.format(data);
    m.hora = horaLocal.format(data);
    m.busca = textoBusca([m.nome, m.descricao, m.origem, m.registradoPor].join(' '));
  }
  exibir(`<section id="extratoGeral">
  ${voltar('financeiro', 'periodo:' + inicio + ':' + fim)}
  <div class="ex-topo"><h1>Extrato geral</h1><button class="ex-botao" id="exPdf">${icone('pdf')}Gerar PDF</button></div>
  <div id="exPeriodo"></div>
  <div class="saldo"><div>Saldo do período<strong id="exSaldo"></strong></div>
   <div class="ex-tot"><div>↙ Entradas<b id="exEntradas"></b></div><div>↗ Saídas<b id="exSaidas"></b></div></div>
  </div>
  <div class="ex-filtros">
   <div class="ex-par"><button id="exDatas" aria-expanded="false" aria-controls="exForm">Período ▾</button>
   <select id="exTipo" aria-label="Tipo de movimentação">${tipos.map(t => '<option>' + t + '</option>').join('')}</select></div>
   <form id="exForm" hidden><div class="datas-fin"><div><label for="exDe">De</label><input type="date" required id="exDe" value="${inicio}"></div>
   <div><label for="exAte">Até</label><input type="date" required id="exAte" value="${fim}"></div></div><button class="acao">Consultar período</button></form>
   <div class="abas ex-entregas-filtro" aria-label="Modalidade da venda">${Object.entries(modos).map(([k, n]) => `<button data-modo="${k}" aria-pressed="${k === 'todas'}" class="${k === 'todas' ? 'ativo' : ''}">${n}</button>`).join('')}</div>
   <div class="ex-busca">${icone('buscaExtrato')}<input id="exBusca" type="search" aria-label="Buscar cliente ou descrição" placeholder="Buscar cliente ou descrição"></div>
  </div>
  <div id="exLista"></div>
  <small class="ex-nota">Fiado e Pix pendente indicam como a venda foi registrada. Só o recebimento entra no caixa.</small>
 </section>`);
  const tipo = $('#exTipo'), busca = $('#exBusca'), pdf = $('#exPdf'), form = $('#exForm');
  $('#exDatas').onclick = e => {
    form.hidden = !form.hidden;
    e.currentTarget.setAttribute('aria-expanded', String(!form.hidden));
  };
  form.onsubmit = e => {
    e.preventDefault();
    const de = $('#exDe').value, ate = $('#exAte').value;
    if (de > ate) return aviso('A data inicial não pode ser maior que a final.');
    abrir('extrato', de + ':' + ate);
  };
  function linha(m) {
    const sinal = m.classe === 'entrada' ? '+ ' : m.classe === 'saida' ? '− ' : '';
    return `<details class="ex-${m.classe}"><summary>
   <span class="ex-icone">${icone(m.classe === 'saida' ? 'seta' : m.classe)}</span>
   <span class="ex-desc"><b>${escapar(m.nome)}</b><small>${m.hora} · ${escapar(m.descricao)}</small>${m.grupo === 'Vendas' ? '<small class="ex-status-entrega">' + situacaoEntrega(m) + '</small>' : ''}</span>
   <span class="ex-valor"><b>${sinal}${moeda(m.centavos / 100)}</b><span>${m.tipo}</span></span></summary>
   <small>${escapar(m.origem)} · Registro por ${escapar(m.registradoPor || 'responsável não informado')}${m.dataEntrega ? ' · Entregue em ' + instante(m.dataEntrega) + ' por ' + escapar(m.entreguePor) : ''}</small></details>`;
  }
  function filtrar() {
    const termo = textoBusca(busca.value), grupos = new Map();
    let entradas = 0, saidas = 0;
    for (const m of linhas) {
      if (modo !== 'todas' && m.entrega !== (modo === 'entregas')) continue;
      if (tipo.selectedIndex && m.grupo !== tipo.value && m.tipo !== tipo.value) continue;
      if (!m.busca.includes(termo)) continue;
      if (!grupos.has(m.dia)) grupos.set(m.dia, []);
      grupos.get(m.dia).push(m);
      if (m.classe === 'entrada') entradas += m.centavos;
      if (m.classe === 'saida') saidas += m.centavos;
    }
    $('#exPeriodo').textContent = dataBR(inicio) + ' até ' + dataBR(fim) + ' · ' + modos[modo] + ' · ' + tipo.value + (termo ? ' · ' + busca.value : '');
    $('#exSaldo').textContent = moeda((entradas - saidas) / 100);
    $('#exEntradas').textContent = moeda(entradas / 100);
    $('#exSaidas').textContent = moeda(saidas / 100);
    pdf.disabled = !grupos.size;
    $('#exLista').innerHTML = Array.from(grupos, ([dia, lista]) =>
      `<div class="ex-dia"><b>${dataBR(dia)}</b><small>${lista.length} registro${lista.length === 1 ? '' : 's'}</small></div>` +
      lista.map(linha).join('')).join('') || '<p class="ex-nota">Nenhuma movimentação encontrada.</p>';
  }
  for (const b of document.querySelectorAll('[data-modo]')) b.onclick = () => {
    modo = b.dataset.modo;
    for (const outro of document.querySelectorAll('[data-modo]')) {
      const ativo = outro === b; outro.classList.toggle('ativo', ativo); outro.setAttribute('aria-pressed', String(ativo));
    }
    filtrar();
  };
  busca.oninput = tipo.onchange = filtrar;
  pdf.onclick = () => {
    const tituloOriginal = document.title;

    document.title = `SimonAguas-Extrato-${inicio}`;

    try {
      window.print();
    } finally {
      document.title = tituloOriginal;
    }
  };
  filtrar();
}

// O acompanhamento da entrega não altera caixa, pagamento, empréstimo ou estoque.
function situacaoEntrega(v) {
  if (!v.entrega) return 'Retirada';
  if (v.dataEntrega) return 'Entregue';
  return v.entregaAcompanhada ? 'A entregar' : 'Sem confirmação';
}
function atalhoEntregas(r) {
  const n = r?.pendentes;
  return `<button class="entrega-atalho" data-go="entregas">
   <span>${icone('caminhao')} Entregas de hoje</span>
   <span class="${n ? 'entrega-alerta' : ''}">${n == null ? 'Consultar' : n ? n + ' ' + (n === 1 ? 'pendente' : 'pendentes') : 'Em dia'} ›</span>
 </button>`;
}
function mostrarEntregas(lista, entregues = false) {
  const pendentes = lista.filter(e => e.venda.entregaAcompanhada && !e.venda.dataEntrega);
  const antigas = lista.filter(e => !e.venda.entregaAcompanhada && !e.venda.dataEntrega);
  const finalizadas = lista.filter(e => e.venda.dataEntrega).sort((a, b) => Date.parse(b.venda.dataEntrega) - Date.parse(a.venda.dataEntrega));
  exibir(voltar('inicio') + `<div class="ex-topo"><h1>Entregas de hoje</h1><small>${dataBR(hoje())}</small></div>
 <div class="abas entrega-abas">
 ${abas('entregas', entregues ? 'entregues' : 'diario', { diario: 'Pendentes (' + pendentes.length + ')', entregues: 'Entregues (' + finalizadas.length + ')' })}
 </div>
 <div class="ex-busca">${icone('buscaExtrato')}<input id="buscaEntrega" type="search" placeholder="Buscar cliente ou endereço" aria-label="Buscar cliente ou endereço"></div>
 <button class="entrega-atualizar" data-go="entregas" data-periodo="${entregues ? 'entregues' : 'diario'}">Atualizar lista</button>
 <div id="listaEntregas"></div>`);
  function cartao(e) {
    const v = e.venda, concluida = !!v.dataEntrega, antiga = !v.entregaAcompanhada;
    const pagamento = v.saldoPendente > 0 ? v.situacao : v.formaPagamento || 'Pago';
    return `<article class="entrega-cartao">
   <div class="entrega-topo"><h2>${escapar(v.nomeCliente)}</h2><span class="entrega-tag ${concluida ? 'entrega-ok' : ''}">${concluida ? '✓ Entregue' : antiga ? 'Sem confirmação' : 'A entregar'}</span></div>
   <p>${escapar(e.endereco || 'Endereço não informado')}</p>
   ${e.pontoReferencia ? `<small>${escapar(e.pontoReferencia)}</small>` : ''}
   <small class="entrega-data">Pedido: ${instante(v.dataVenda)}</small>
   <div class="entrega-itens">
    <div>${v.itens.map(i => `<div>${i.quantidade} × ${escapar(i.nomeProduto)} <small>${i.modalidade === 'GarrafaoCompleto' ? 'Completo' : i.modalidade === 'Transferencia' ? 'Transferência' : 'Troca'}</small></div>`).join('')}</div>
    <b>${moeda(v.valorTotal)}</b>
   </div>
   <small>Pagamento: ${escapar(pagamento)}</small>
   ${concluida ? `<p class="entrega-confirmada">Entregue em ${instante(v.dataEntrega)} por ${escapar(v.entreguePor || 'responsável não informado')}</p>` :
        `<button class="acao" data-confirmar-entrega="${v.id}" data-nome="${escapar(v.nomeCliente)}">✓ Confirmar entrega</button>`}
   </article>`;
  }
  function filtrar() {
    const termo = textoBusca($('#buscaEntrega').value);
    const combina = e => textoBusca([e.venda.nomeCliente, e.endereco, e.pontoReferencia, e.telefone].join(' ')).includes(termo);
    const primarias = (entregues ? finalizadas : pendentes).filter(combina);
    const semConfirmacao = entregues ? [] : antigas.filter(combina);
    $('#listaEntregas').innerHTML = (primarias.map(cartao).join('') || `<p class="dica">${termo ? 'Nenhuma entrega encontrada.' : entregues ? 'Nenhuma entrega confirmada hoje.' : 'Nenhuma entrega pendente.'}</p>`) +
      (semConfirmacao.length ? '<h2>Vendas anteriores à atualização</h2><p class="dica">Estas vendas de hoje não têm confirmação conhecida. Confirme somente as que realmente foram entregues.</p>' + semConfirmacao.map(cartao).join('') : '');
  }
  $('#buscaEntrega').oninput = filtrar; filtrar();
}
async function confirmarEntrega(botao, id) {
  if (enviando || offline) return;
  if (!window.confirm('Confirmar a entrega para ' + botao.dataset.nome + '? O pagamento permanece como está.')) return;
  enviando = true; botao.disabled = true; aviso();
  try {
    await api('entregas/' + id + '/confirmar', {});
    await abrir('entregas', 'diario');
    if (telaAtual === 'entregas') aviso('Entrega confirmada. Você pode consultar em Entregues.', true);
  } catch (e) {
    if (e.status === 401 || e.status === 403) { login(e.message); return; }
    aviso(e.message + ' Atualize a lista antes de tentar novamente.');
  } finally { enviando = false; botao.disabled = false; }
}

// Assistente Simon — etapa 12.3. Texto e OCR local de novos pedidos.
// O servidor prepara o texto comercial; nenhum conteúdo é enviado ao Gemini
// sem autorização específica. Ainda não há registro definitivo nesta tela.
const simonLimiteTextoOcr = 14000;
const simonLimiteArquivo = 20 * 1024 * 1024;
const simonLimitePixels = 45000000;
// Até seis requisições OCR por print: respeita a janela existente do servidor.
// Sobreposição mantém linhas cortadas na borda visíveis na faixa seguinte.
function simonFaixasImagem(w, h, bytes) {
  if (w <= 0 || h <= 0 || w * h > simonLimitePixels || w > 4000 || h > 15000)
    throw Error('Imagem muito grande. Use uma captura de até 4000 × 15000 px e 45 megapixels.');
  if (h <= 2500 && w*h <= 5000000 && bytes <= 5*1024*1024) return [];
  const altura = Math.min(2600, Math.floor(4500000 / w));
  const sobreposicao = 120;
  if (altura <= sobreposicao) throw Error('Reduza a largura da imagem.');
  const partes = [];
  for (let y = 0; y < h;) {
    const tamanho = Math.min(altura, h-y);
    partes.push({y, h:tamanho});
    if (y+tamanho >= h) break;
    y += tamanho-sobreposicao;
  }
  if (partes.length > 6) throw Error('Print muito longo para uma única leitura. Divida a conversa em capturas menores.');
  return partes;
}
function simonOcrValido(d) {
  return d?.requerRevisao === true && d.envioAutorizado === false && d.requisicoesGemini === 0 &&
    typeof d.textoLimpo === 'string' && !!d.textoLimpo.trim() && typeof d.textoOriginal === 'string' &&
    typeof d.textoProtegido === 'string' && Array.isArray(d.dadosIdentificados);
}
function simonJuntarOcr(partes) {
  if (!partes.length || !partes.every(simonOcrValido)) throw Error('Extração incompleta. Nenhuma parte será interpretada.');
  const texto = partes.map((p,i) => '[Faixa ' + (i+1) + ' de ' + partes.length + ' — ordem de cima para baixo; bordas podem repetir]\n' + p.textoOriginal.trim()).join('\n\n');
  return {textoOriginal:texto, textoLimpo:texto, textoProtegido:'',
    dadosIdentificados:[], requerRevisao:true, envioAutorizado:false, requisicoesGemini:0, partes:partes.length};
}
async function apiAssistente(rota, metodo = 'POST', dados, prazo = 20000, tipoBinario = null) {
  const { token } = await api(auth + 'csrf');
  if (typeof token !== 'string' || !token) throw Error('Não foi possível obter a proteção da sessão.');
  const op = {
    method: metodo, credentials: 'same-origin', cache: 'no-store', redirect: 'error',
    headers: { 'X-CSRF-TOKEN': token }, signal: AbortSignal.timeout(prazo)
  };
  if (dados !== undefined) {
    op.headers['Content-Type'] = tipoBinario || 'application/json';
    op.body = tipoBinario ? dados : JSON.stringify(dados);
  }
  let r;
  try { r = await fetch('/api/assistente/' + rota, op); }
  catch { throw Error('Não foi possível obter a resposta do servidor. Confira a conexão.'); }
  if (r.status === 204) return;
  let json;
  try { json = await r.json(); } catch { json = null; }
  if (!r.ok) {
    const mensagem = {
      401: 'Sua sessão terminou. Entre novamente.',
      403: 'O acesso ao assistente está restrito.',
      429: 'Limite de solicitações atingido. Aguarde antes de tentar novamente.'
    }[r.status] || (typeof json?.mensagem === 'string' ? json.mensagem : null) ||
      (r.status === 404 ? 'O assistente ou esta revisão não está disponível.' : 'Não foi possível concluir a solicitação.');
    throw Object.assign(Error(mensagem), { status: r.status });
  }
  if (!json || typeof json !== 'object') throw Error('Resposta inesperada do assistente.');
  return json;
}
function simonId(id) {
  return typeof id === 'string' && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(id);
}
// Destinos reais e fixos. A IA nunca fornece uma URL, um ID de cliente
// ou um comando de escrita. Apenas nomes de telas conhecidos viram atalhos.
const simonDestinos = Object.freeze({
  'nova venda': ['venda'],
  'novo cliente': ['novo'],
  'contas a receber': ['receber'],
  'a receber': ['receber'],
  'garrafões emprestados': ['garrafoes'],
  'estoque e compras': ['estoque'],
  'estoque atual': ['estoque'],
  'histórico de compras': ['estoque', 'compras'],
  'nova compra': ['novaCompra'],
  'nova despesa': ['novaDespesa'],
  'entregas de hoje': ['entregas'],
  'extrato geral': ['extrato'],
  'minha conta': ['conta'],
  'menu mais': ['mais'],
  'mais': ['mais'],
  'clientes': ['clientes'],
  'financeiro': ['financeiro'],
  'despesas': ['despesas'],
  'início': ['inicio']
});
function simonTrechosNavegacao(texto) {
  const nomes = Object.keys(simonDestinos).sort((a, b) => b.length - a.length);
  const padrao = new RegExp('(?<![\\p{L}\\p{N}_])(?:' + nomes.join('|') + ')(?![\\p{L}\\p{N}_])', 'giu');
  const trechos = [];
  let inicio = 0;
  for (const m of texto.matchAll(padrao)) {
    const nome = m[0].toLocaleLowerCase('pt-BR');
    // Palavras isoladas são títulos de tela apenas quando capitalizadas;
    // evita destacar cada menção informal a clientes ou despesas.
    if (!nome.includes(' ') && m[0][0] === m[0][0].toLocaleLowerCase('pt-BR')) continue;
    if (m.index > inicio) trechos.push({ texto: texto.slice(inicio, m.index) });
    trechos.push({ texto: m[0], destino: simonDestinos[nome] });
    inicio = m.index + m[0].length;
  }
  if (inicio < texto.length) trechos.push({ texto: texto.slice(inicio) });
  return trechos;
}
function encerrarAssistente() {
  liberarAssistente?.();
  liberarAssistente = null;
  pausarAssistente = null;
}
function descartarRetornoAssistente() {
  const anterior = retornoAssistente;
  retornoAssistente = null;
  anterior?.descartar();
}
// Consultas de leitura com destinos fixos. Nenhuma resposta comercial é enviada
// ao Gemini; a classificação local evita gastar cota nas perguntas comuns.
function simonNormalizarConsulta(s) {
  return String(s??'').normalize('NFD').replace(/\p{M}/gu,'').toLowerCase().trim().replace(/\s+/g,' ');
}
function simonMarcaNormalizada(nome) {
  const n=simonNormalizarConsulta(nome);
  const junto=n.replace(/[\s-]+/g,'');
  return ['demoagua','testeagua'].includes(junto)?junto:n;
}
function simonConsultaLocal(texto) {
  if(typeof texto!=='string'||texto.length>250||/[\r\n;]/.test(texto))return null;
  const n=simonNormalizarConsulta(texto).replace(/[?!.,]+$/,'').trim()
    .replace(/^(?:simon[,:]?\s+|por favor[,:]?\s+|me diga[,:]?\s+)/,'');
  const periodo=n.match(/\s+(?:de )?(hoje|ontem|(?:essa|esta|nesta|nessa|na|da) semana|(?:esse|este|neste|nesse|no|do) mes)$/);
  const assunto=periodo?n.slice(0,periodo.index):n;
  if(/^(?:quanto (?:eu )?(?:vendi|recebi|gastei|lucrei)|quanto (?:foi|e) (?:o |a )?(?:saldo|lucro|total vendido|total recebido|total de despesas)|(?:qual (?:foi |e )?|mostr[ea] |consult[ea] )?(?:o |meu )?(?:saldo (?:de caixa|do caixa)|saldo|lucro|resumo financeiro|movimento|faturamento|total vendido|total recebido|total de despesas)|resumo (?:do caixa|das vendas))$/.test(assunto))
    return {assunto:'financeiro',periodo:periodo?.[1]==='ontem'?'ontem':periodo?.[1].includes('semana')?'semanal':periodo?.[1].includes('mes')?'mensal':'diario'};
  if(/^(?:(?:quanto|quem) (?:esta |ta |ainda )?(?:devendo|deve)|quem (?:me )?deve|quem (?:esta|ta) me devendo|quanto (?:tenho|tem|falta) (?:a |pra |para )?receber|quanto (?:tenho|tem) (?:de )?(?:fiado|pix pendente)|(?:mostr[ea] |consult[ea] |qual o total d[eo] )?(?:contas a receber|a receber|fiado|pix pendente|pendencias de pagamento))$/.test(n))
    return {assunto:'receber',filtro:n.includes('fiado')?'fiado':n.includes('pix')?'pix':'todos'};
  if(/^(?:como (?:esta|ta) (?:o |meu |nosso )?estoque|(?:(?:mostr[ea] |consult[ea] |qual (?:e )?o )?(?:estoque(?: atual)?|estoque e compras)|quant[oa]s? (?:aguas|garrafoes|galoes) (?:tem|temos|tenho) (?:no|em) estoque))$/.test(n))
    return {assunto:'estoque'};
  if(/^(?:(?:mostr[ea] |consult[ea] |quantos |quais os )?garrafoes emprestados|quantos garrafoes (?:tenho|temos|tem) emprestados|quem (?:esta|tem) com garrafao emprestado|quem tem garrafoes emprestados)$/.test(n))
    return {assunto:'emprestimos'};
  const entregasCliente=n.match(/^(?:(?:mostr[ea] |consult[ea] |quais (?:sao )?(?:as )?|quantas )?entregas pendentes (?:de|do|da|para) |(?:tem|ha) entregas pendentes (?:de|do|da|para) )(.+)$/);
  if(entregasCliente?.[1]?.length<=100)return {assunto:'entregas',cliente:entregasCliente[1]};
  if(/^(?:(?:mostr[ea] |consult[ea] |quais (?:sao )?as |quantas )?entregas (?:de hoje|pendentes)|quantas entregas faltam(?: hoje)?|quem falta entregar(?: hoje)?)$/.test(n))
    return {assunto:'entregas'};
  let m=n.match(/^(?:quanto (?:o |a )?(.+?) (?:me )?deve|quanto (?:o |a )?(.+?) (?:esta |ta )?devendo|qual (?:e )?a divida d(?:e|o|a) (.+)|pendencias d(?:e|o|a) (.+)|quantos garrafoes (?:o |a )?(.+?) (?:tem|esta com)(?: emprestados)?|(?:saldo|ficha|dados|garrafoes emprestados) d(?:e|o|a) (.+)|(.+?) (?:me )?deve quanto)$/);
  if(m){
    const cliente=m.slice(1).find(Boolean);
    if(cliente?.length<=100&&!/^(?:hoje|ontem|amanha|todos|clientes|se |eu )/.test(cliente))
      return {assunto:'cliente',cliente};
  }
  m=n.match(/^(?:(?:mostr[ea] |consult[ea] )?(?:o )?historico (?:de vendas )?d(?:e|o|a) |(?:qual (?:foi|e) a )?(?:ultima compra|ultima venda) d(?:e|o|a) )(.+)$/);
  if(m?.[1]?.length<=100)return {assunto:'historico_cliente',cliente:m[1]};
  return null;
}

// Classificação local deliberadamente conservadora: um único gasto ou compra
// inequívoca, sem perguntas, condicionais, números ambíguos nem histórico OCR.
function simonSugestaoLocal(texto) {
  if(typeof texto!=='string'||texto.length>250||/[?;\r\n]/.test(texto))return null;
  const n=simonNormalizarConsulta(texto).replace(/[.!]+$/,'').trim();
  if(/^(?:como (?:eu )?(?:faco para |posso )?(?:registrar|cadastrar|lancar) (?:uma )?despesa)$/.test(n))return null;
  // Apenas frases de entrega já realizada ou pedido explícito de revisão.
  // Nunca escolhe uma venda pelo texto nem considera pagamento comprovado.
  const pagamento=n.match(/ e pagou(?: (?:r\$ ?)?(\d+(?:[,.]\d{1,2})?)(?: reais?)?)? (?:no|via|em|pelo) (pix|dinheiro)$/);
  const entregaTexto=pagamento?n.slice(0,pagamento.index):n;
  let entrega=entregaTexto.match(/^(?:ja )?entreguei (?:(?:para|ao|a) )?(?:(?:as? |os? )?(?:(?:\d+|um|uma|dois|duas|tres|quatro|cinco) )?(?:aguas?|garrafoes?|galoes?|pedido|entrega)(?: (?:do|da|de|para) | ))?(.+)$/);
  if(!entrega)entrega=entregaTexto.match(/^(?:confirm(?:e|ar) (?:a )?entrega (?:de|do|da|para) |(?:marcar|marque) (?:a )?entrega (?:de|do|da|para) )(.+)$/);
  if(!entrega)entrega=entregaTexto.match(/^(.+?) recebeu (?:as? aguas?|os? garrafoes|o pedido|a entrega)$/);
  if(entrega&&/^[\p{L}][\p{L} '’-]{0,99}$/u.test(entrega[1])&&!/\b(?:amanha|ontem|hoje|nao|se|quando|mas|todos|todas|e|ou|pagar|pagou|devolver|cancelar|faltou|parte|parcialmente|parcial|metade|incompleta)\b/.test(entrega[1]))
    return {tipo:'entrega',entrega:{cliente:entrega[1],formaPagamento:pagamento?.[2]||null,valorPagamentoInformado:pagamento?.[1]?Number(pagamento[1].replace(',','.')):null}};
  if(/^(?:confirmar entrega|registrar entrega|marcar entrega)$/.test(n))return {tipo:'entrega',entrega:{cliente:''}};
  const quitacao=n.match(/^([\p{L}][\p{L} '’-]{0,99}) pagou (?:os? )?(?:r\$ ?)?(\d+(?:[,.]\d{1,2})?)(?: reais?)? (?:no|via|em|pelo) (pix|dinheiro)$/u);
  if(quitacao&&!/\b(?:se|quando|nao|amanha|ontem|hoje|eu|ele|ela|e|ou|vou|parte)\b/.test(quitacao[1])){
    const valor=Number(quitacao[2].replace(',','.'));
    if(valor>0&&valor<=9999999999.99)return {tipo:'quitacao',pedido:{intencao:'informar_pagamento',cliente:quitacao[1],formaPagamento:quitacao[3],valorPagamentoInformado:valor}};
  }
  const moedaBR=t=>t==null?null:Number(t.replace(',','.'));
  const descricao=t=>({combustivel:'Combustível',manutencao:'Manutenção',salario:'Salário',salarios:'Salários','energia eletrica':'Energia elétrica',pecas:'Peças'})[t]||t[0].toUpperCase()+t.slice(1);
  const dia='(hoje|ontem|\\d{4}-\\d{2}-\\d{2})';
  const tipos='gasolina|diesel|combustivel|abastecimento|energia|energia eletrica|conta de luz|luz|internet|aluguel|agua do estabelecimento|manutencao|conserto|reparo|pecas|salario|salarios|pagamento de funcionarios';
  let m=n.match(new RegExp('^(?:gastei|paguei|regist(?:re|ra)(?: uma despesa de)?) (?:r\\$ ?)?(\\d+(?:[,.]\\d{1,2})?)\\s*(?:(?:real|reais)\\s+)?(?:de|com|em|pela?) ('+tipos+')(?: '+dia+')?$'));
  if(m)return {tipo:'despesa',despesa:{categoria:m[2],descricao:descricao(m[2]),valor:moedaBR(m[1]),data:m[3]||null}};
  m=n.match(new RegExp('^(?:gastei dinheiro com|paguei (?:a|o)) ('+tipos+')(?: '+dia+')?$'));
  if(m)return {tipo:'despesa',despesa:{categoria:m[1],descricao:descricao(m[1]),valor:null,data:m[2]||null}};
  m=n.match(new RegExp('^(?:comprei|regist(?:re|ra) (?:uma )?compra de) (\\d+) (?:garrafoes? (?:de )?|aguas? (?:de )?|unidades? (?:de )?)?(demo[ -]?agua|teste[ -]?agua)(?: (?:por|a) (?:r\\$ ?)?(\\d+(?:[,.]\\d{1,2})?)\\s*(?:(?:real|reais)\\s+)?(?:cada|por unidade))?(?: '+dia+')?$'));
  if(m)return {tipo:'compra',compra:{produto:m[2],quantidade:Number(m[1]),custoUnitario:moedaBR(m[3]),data:m[4]||null}};
  return null;
}
function simonCategoriaDespesa(categorias,categoria,descricao){
  const normal=simonNormalizarConsulta;
  const nome=normal(categoria), desc=normal(descricao);
  const unica=n=>{const m=categorias.filter(c=>normal(c.nome)===n);return m.length===1?m[0].id:null;};
  const exata=unica(nome);
  if(exata!=null&&nome!=='outras despesas')return exata;
  const texto=nome+' '+desc;
  const regras=[
    [/\b(gasolina|diesel|combustivel|abastecimento)\b/,'combustivel'],
    [/\b(energia|luz|internet|aluguel|agua do estabelecimento)\b/,'contas do estabelecimento'],
    [/\b(manutencao|conserto|reparo|pecas?)\b/,'manutencao'],
    [/\b(salarios?|funcionarios?|folha de pagamento)\b/,'salarios']
  ];
  const grupos=regras.filter(([re])=>re.test(texto)).map(([,cat])=>cat);
  if(grupos.length>1)return null;
  if(grupos.length===1){const id=unica(grupos[0]);if(id!=null)return id;}
  return exata??unica('outras despesas');
}

// Administração por comandos explícitos do próprio funcionário, fora do Gemini.
// Valores e nomes apenas preenchem o formulário; não autorizam nenhuma escrita.
function simonAdministracaoLocal(texto) {
  if(typeof texto!=='string'||texto.length>4000)return null;
  const original=texto.trim().replace(/^(?:simon[, :] +|por favor,? +)/i,'');
  const n=simonNormalizarConsulta(original);
  const coletivo=n.match(/^(aumente|aumentar|reduza|reduzir) (?:o preco de )?todas as trocas em (?:r\$\s*)?(\d+(?:[,.]\d{1,2})?)\s*(%|por cento|reais?)?[.!]?$/);
  if(coletivo)return {tipo:'admin-preco-lote',escopo:'todos',modalidade:'troca',modo:coletivo[3]==='%'||coletivo[3]==='por cento'?'percentual':'somar',valor:Number(coletivo[2].replace(',','.'))*(coletivo[1].startsWith('redu')?-1:1)};
  if (/\b(?:e|depois|tambem|alem disso|;)\s+(?:cadastre|cadastrar|registre|registrar|atualize|atualizar|edite|editar|altere|alterar|mude|mudar|reajuste|reajustar|aumente|aumentar|reduza|reduzir|mostre|consulte|venda|vender|lance|lancar|compre|comprar|quite|quitar|entregue|entregar)\b/.test(n) ||
      /\b(?:todos|todas|coletivo|coletiva|percentual|por cento|ambos|ambas)\b|%/.test(n)) return null;
  if (/^(?:ajustar|alterar|reajustar|atualizar) (?:os )?precos?[.!]?$/.test(n))
    return {tipo:'admin-preco',produto:'',modalidade:'',valor:''};
  const cliente=n.match(/^(?:(?:quero|preciso) (?:cadastrar|registrar|adicionar)|(?:cadastre|cadastrar|cadastra|registre|registrar|adicione|adicionar|crie|criar)) (?:um |uma )?(?:novo |nova )?cliente(?: novo)?(?:\s|:|$)/);
  if(cliente||/^(?:novo cliente|nova cliente)[.!]?$/.test(n)){
    // Nome simples e campos explicitamente rotulados são sugestões.
    // A solicitação administrativa fica no próprio chat e não segue ao Gemini.
    const prefixo=original.match(/^(?:(?:quero|preciso) (?:cadastrar|registrar|adicionar)|(?:cadastre|cadastrar|cadastra|registre|registrar|adicione|adicionar|crie|criar)) (?:um |uma )?(?:novo |nova )?cliente(?: novo)?(?:\s*[:,-]?\s*)/iu);
    const resto=(prefixo?original.slice(prefixo[0].length):'').replace(/^chamad[oa]\s+/iu,'').trim();
    const partes=resto.split(/[,;\n]\s*(telefone|celular|whatsapp|endere[cç]o|ponto de refer[eê]ncia|refer[eê]ncia)\s*:?\s*/iu);
    const nome=partes[0].replace(/[.!]+$/,'').trim();
    const dados={tipo:'admin-cliente',nome:/^[\p{L}][\p{L} '’-]{1,99}$/u.test(nome)&&!/\b(?:telefone|endereco|mora|com|que|para|e|depois|tambem)\b/.test(simonNormalizarConsulta(nome))?nome:''};
    const preenchidos=new Set();
    for(let i=1;i<partes.length;i+=2){
      const rot=simonNormalizarConsulta(partes[i]),v=partes[i+1].trim();
      const chave=rot==='endereco'?'endereco':rot.includes('referencia')?'pontoReferencia':'telefone';
      if(preenchidos.has(chave)){dados[chave]='';continue;}
      preenchidos.add(chave);
      dados[chave]=v.length<=(chave==='telefone'?40:250)?v:'';
    }
    return dados.nome || !resto ? dados : null;
  }
  const editar=original.match(/^(?:(?:quero|preciso) )?(?:atualiz(?:ar|e|a)|edit(?:ar|e|a)|alter(?:ar|e|a)|corrig(?:ir|a)) (?:o |a )?(?:cadastro (?:do |da |de )?)?(?:cliente)(?:\s*[:,-]?\s*)(.*)$/iu);
  if(editar){const nome=editar[1].replace(/[.!]+$/,'').trim();return !nome||(/^[\p{L}][\p{L} '’-]{1,99}$/u.test(nome)&&! /\b(?:telefone|endereco|mora|para|mudou|nome|referencia|com|agora)\b/.test(simonNormalizarConsulta(nome)))?{tipo:'admin-editar-cliente',nome}:null;}
  const marca=n.match(/\b(demo[ -]?agua|teste[ -]?agua)\b/g)||[];
  const produto=marca.length===1?marca[0]:'';
  const preco=/\bprecos?\b/.test(n)||(!!produto&&/\bvalores?\b/.test(n));
  const comando=/^(?:(?:quero|preciso) )?(?:ajust(?:ar|e|a)|alter(?:ar|e|a)|mud(?:ar|e|a)|reajust(?:ar|e|a)|atualiz(?:ar|e|a)|defin(?:ir|a)|aument(?:ar|e|a)|reduz(?:ir|a)|corrig(?:ir|a))\b/.test(n);
  if((comando&&preco)||/^(?:reajuste de precos?|alteracao de precos?|novo preco)\b/.test(n)){
    const modalidade=/\b(?:adicional|taxa)\b/.test(n)&&/\btransferencia\b/.test(n)?'adicional':
      /\bcomplet[oa]\b/.test(n)&&! /\btroca\b/.test(n)?'completo':
      /\btroca\b/.test(n)&&! /\bcomplet[oa]\b/.test(n)?'troca':'';
    const m=n.match(/(?:\bpara|\bpor)\s+(?:r\$\s*)?(\d+(?:[,.]\d{1,2})?)\s*(?:reais?)?[.!]?$/);
    return produto&&modalidade&&m?{tipo:'admin-preco',produto,modalidade,valor:m[1].replace(',','.')}:null;
  }
  if(/^(?:precos?(?: atuais)?|tabela de precos?|(?:(?:mostrar|mostre|consultar|consulte) |quais (?:sao )?)(?:os )?precos?)(?:\b|$)/.test(n)||
     (marca.length===1&&/^(?:quanto custa|qual (?:e )?o preco)\b/.test(n)))
    return {tipo:'admin-consulta-precos',produto};
  return null;
}

function mostrarAssistente() {
  document.body.classList.add('tela-assistente');
  if (retornoAssistente) {
    const anterior = retornoAssistente;
    retornoAssistente = null;
    if (anterior.usuario === sessao?.usuario && !sessao.trocaObrigatoria) {
      anterior.restaurar();
      return;
    }
    anterior.descartar();
  }
  exibir(`<section class="simon-assistente" aria-labelledby="simonTitulo">
    <div class="simon-boasvindas">
      <div class="simon-robo simon-robo-grande">${icone('assistente')}</div>
      <div><div class="simon-titulo"><h1 id="simonTitulo">Assistente Simon</h1><span class="simon-beta">Beta</span></div>
      <p>Tire dúvidas ou envie pedidos por texto e imagem.</p></div>
    </div>
    <div class="simon-cota" title="Limite local diário do Simon; renova à meia-noite em Los Angeles. Não representa o saldo do provedor.">
      <div class="simon-cota-linha">
        <b>Cota diária</b>
        <span id="simonCotaTexto" role="status">Consultando…</span>
      </div>
      <progress id="simonCotaBarra" max="1" aria-label="Requisições diárias utilizadas"></progress>
    </div>
    <div class="simon-conversa-topo">
      <span>Conversa</span>
      <button type="button" id="simonLimpar" aria-label="Limpar conversa" disabled>${icone('limpar')} Limpar</button>
    </div>
    <div class="simon-conversa" id="simonConversa" role="log" aria-label="Conversa com o Assistente Simon" aria-live="polite">
      <div class="simon-mensagem simon-resposta">
        <div class="simon-robo">${icone('assistente')}</div>
        <div class="simon-balao">
          <p>Olá! Como posso ajudar?</p>
          <small>Posso consultar dados, preparar vendas, quitar pagamentos, registrar devoluções, despesas, compras de água, confirmar entregas, cadastrar e atualizar clientes e ajustar preços.</small>
        </div>
      </div>
      <p class="simon-nota">Confira a prévia antes de autorizar o Gemini. O OCR é processado no Simon Águas, sem enviar a imagem ao Gemini.</p>
    </div>
    <div class="simon-compositor">
      <p id="simonStatus" class="simon-status" role="status" hidden></p>
      <div id="simonAnexo" class="simon-anexo" hidden>
        <canvas id="simonMiniatura" role="img" aria-label="Prévia da imagem anexada"></canvas>
        <div><b id="simonNomeArquivo"></b><small id="simonEstadoAnexo">Pronta para extrair o texto no Simon Águas</small>
          <button type="button" id="simonRecortar" class="simon-recortar">${icone('recortar')} Recortar</button>
        </div>
        <button id="simonRemover" type="button" aria-label="Remover imagem">${icone('fechar')}</button>
      </div>
      <form id="assistenteForm">
        <input id="simonArquivo" type="file" accept="image/jpeg,image/png,image/webp" hidden>
        <button type="button" class="simon-anexar" id="simonAnexar" aria-label="Anexar imagem" title="Anexar imagem">${icone('anexo')}</button>
        <div class="simon-campo">
          <textarea id="simonTexto" rows="1" maxlength="4000" placeholder="Digite uma mensagem..." aria-label="Mensagem"></textarea>
          <button type="button" id="simonImagem" aria-label="Selecionar imagem" title="Selecionar imagem">${icone('imagem')}</button>
        </div>
        <button type="submit" class="simon-enviar" id="simonEnviar" aria-label="Enviar mensagem" title="Enviar mensagem" disabled>${icone('enviar')}</button>
      </form>
    </div>
    <dialog id="simonDialogRecorte" class="simon-dialog-recorte" aria-labelledby="simonTituloRecorte">
      <div class="simon-recorte-topo">
        <h2 id="simonTituloRecorte">Recortar imagem</h2>
        <button id="simonFecharRecorte" type="button" aria-label="Cancelar recorte">${icone('fechar')}</button>
      </div>
      <p class="simon-recorte-dica">Arraste sobre o balão do pedido para selecionar somente essa área. O restante da imagem não será enviado.</p>
      <canvas id="simonCanvasRecorte" role="img" aria-label="Imagem com área de recorte selecionada"></canvas>
      <p id="simonRecorteStatus" role="status" class="simon-recorte-status"></p>
      <details class="simon-ajuste-recorte">
        <summary>Ajustar bordas da seleção</summary>
        <label for="simonRecorteEsquerda">Esquerda</label><input id="simonRecorteEsquerda" type="range" min="0" max="100" step="1" value="0">
        <label for="simonRecorteTopo">Topo</label><input id="simonRecorteTopo" type="range" min="0" max="100" step="1" value="0">
        <label for="simonRecorteDireita">Direita</label><input id="simonRecorteDireita" type="range" min="0" max="100" step="1" value="100">
        <label for="simonRecorteBase">Base</label><input id="simonRecorteBase" type="range" min="0" max="100" step="1" value="100">
      </details>
      <div class="simon-recorte-acoes">
        <button type="button" id="simonAplicarRecorte" class="simon-primario" disabled>Aplicar recorte</button>
        <button type="button" id="simonRecorteInteiro" class="simon-secundario" disabled>Imagem inteira</button>
        <button type="button" id="simonCancelarRecorte" class="simon-secundario">Cancelar</button>
      </div>
    </dialog>
  </section>`);

  const conversa = $('#simonConversa'), form = $('#assistenteForm');
  const cotaTexto = $('#simonCotaTexto'), cotaBarra = $('#simonCotaBarra');
  const campo = $('#simonTexto'), arquivo = $('#simonArquivo');
  const anexo = $('#simonAnexo'), miniatura = $('#simonMiniatura');
  const nomeArquivo = $('#simonNomeArquivo'), status = $('#simonStatus');
  const limpar = $('#simonLimpar'), enviarLocal = $('#simonEnviar');
  const anexar = $('#simonAnexar'), escolher = $('#simonImagem'), remover = $('#simonRemover');
  const estadoAnexo = $('#simonEstadoAnexo'), recortar = $('#simonRecortar');
  const dialogRecorte = $('#simonDialogRecorte'), canvasRecorte = $('#simonCanvasRecorte');
  const statusRecorte = $('#simonRecorteStatus'), aplicarRecorte = $('#simonAplicarRecorte'), inteiroRecorte = $('#simonRecorteInteiro');
  const bordas = {
    x1: $('#simonRecorteEsquerda'), y1: $('#simonRecorteTopo'),
    x2: $('#simonRecorteDireita'), y2: $('#simonRecorteBase')
  };
  let sessaoRecorte = null;
  const inicial = conversa.innerHTML;
  let selecionado = null, geracao = 0, ativo = true;
  let turnos = [], grupo = null, abertura = Array.from(conversa.children);
  const limiteTurnos = 8;
  let consultaCota = 0;
  let ocupado = false, lendoImagem = false, revisao = null, controles = [], temporizador = null;
  let historico = [];
  let rascunhoImagem = false;
  let linksConversa = [];

  async function atualizarCota() {
    const atual = ++consultaCota;
    try {
      const r = await fetch('/api/assistente/consumo', {
        method: 'GET', cache: 'no-store', credentials: 'same-origin',
        redirect: 'error', signal: AbortSignal.timeout(8000)
      });
      if (!r.ok) throw Error('Consumo indisponível');
      const d = await r.json();
      const { requisicoesHoje: usadas, requisicoesRestantesHoje: restantes,
        limiteRequisicoesPorDia: limite } = d;
      if (![usadas, restantes, limite].every(Number.isSafeInteger) ||
          usadas < 0 || restantes < 0 || limite <= 0 ||
          restantes !== Math.max(0, limite - usadas)) throw Error('Consumo inválido');
      if (!ativo || atual !== consultaCota) return;
      const formatar = n => n.toLocaleString('pt-BR');
      cotaTexto.textContent = formatar(usadas) + '/' + formatar(limite) + ' · ' + formatar(restantes) + ' restantes';
      cotaBarra.hidden = false;
      cotaBarra.max = limite;
      cotaBarra.value = Math.min(usadas, limite);
      cotaBarra.className = restantes === 0 ? 'simon-cota-esgotada' : usadas / limite >= .8 ? 'simon-cota-alerta' : '';
      cotaBarra.setAttribute('aria-valuetext', formatar(usadas) + ' utilizadas de ' + formatar(limite) + ' requisições diárias');
    } catch {
      if (!ativo || atual !== consultaCota) return;
      cotaTexto.textContent = 'Consumo indisponível';
      cotaBarra.hidden = true;
      cotaBarra.removeAttribute('value');
      cotaBarra.removeAttribute('aria-valuetext');
      cotaBarra.className = '';
    }
  }

  // Cada envio do usuário e seus cartões/respostas formam um grupo.
  // Nunca removemos o grupo que contém a revisão em andamento.
  function iniciarTurno() {
    if (turnos.length >= limiteTurnos) {
      const antigo = turnos.shift();
      for (const no of antigo.nos) no.remove();
      linksConversa = linksConversa.filter(b => !antigo.links.includes(b));
      for (const no of abertura) no.remove();
      abertura = [];
    }
    grupo = { nos: [], links: [] };
    turnos.push(grupo);
  }
  function adicionarLinha(linha) {
    conversa.append(linha);
    grupo?.nos.push(linha);
  }

  function mensagemStatus(texto = '') {
    status.textContent = texto;
    status.hidden = !texto;
  }
  function rolar() {
    conversa.scrollTop = conversa.scrollHeight;
    requestAnimationFrame(() => { if (ativo) conversa.scrollTop = conversa.scrollHeight; });
  }
  function atualizar() {
    const bloqueado = ocupado || !!revisao || !!sessaoRecorte;
    campo.disabled = bloqueado;
    arquivo.disabled = anexar.disabled = escolher.disabled = remover.disabled = bloqueado;
    recortar.disabled = bloqueado || lendoImagem || !selecionado;
    enviarLocal.disabled = bloqueado || lendoImagem || (!campo.value.trim() && !selecionado);
    limpar.disabled = ocupado || ['confirmacao','confirmacao-pendente','confirmacao-despesa','confirmacao-compra','confirmacao-entrega','confirmacao-admin'].includes(revisao?.tipo) || (!turnos.length && !selecionado && !campo.value.trim() && !lendoImagem && !revisao);
    campo.style.height = 'auto';
    campo.style.height = Math.min(campo.scrollHeight, 112) + 'px';
    for (const b of controles) b.disabled = ocupado;
    for (const b of linksConversa) b.disabled = bloqueado || lendoImagem || offline;
    if (revisao?.tipo === 'previa' && revisao.autorizar)
      revisao.autorizar.disabled = ocupado || Date.now() >= revisao.expira;
    if (revisao?.tipo === 'ocr') {
      revisao.editor.disabled = ocupado;
      const n = revisao.editor.value.trim().length;
      revisao.preparar.disabled = ocupado || n === 0 || n > simonLimiteTextoOcr;
      revisao.contagem.textContent = n > simonLimiteTextoOcr ? 'Reduza para até ' + simonLimiteTextoOcr + ' caracteres.' : n + '/' + simonLimiteTextoOcr + ' caracteres';
    }
  }
  function bloquear(valor) {
    ocupado = valor;
    enviando = valor;
    if (ativo) {
      for (const b of document.querySelectorAll('header button, nav button')) b.disabled = valor;
      atualizar();
    }
  }
  function elemento(tag, texto, classe) {
    const no = document.createElement(tag);
    if (texto !== undefined && texto !== null) no.textContent = String(texto);
    if (classe) no.className = classe;
    return no;
  }
  function resposta(texto, classe = '') {
    const linha = elemento('div', null, 'simon-mensagem simon-resposta');
    const robo = elemento('div', null, 'simon-robo');
    robo.innerHTML = icone('assistente');
    const balao = elemento('div', null, 'simon-balao' + (classe ? ' ' + classe : ''));
    if (texto) balao.append(elemento('p', texto));
    linha.append(robo, balao);
    adicionarLinha(linha);
    rolar();
    return { linha, balao };
  }
  function figurinha(balao) {
    const img = elemento('img', null, 'simon-mascote');
    img.src = '/simon-mascote.webp';
    img.alt = ''; // ornamento visual, não repete a resposta para leitores de tela
    img.width = 360;
    img.height = 303;
    img.decoding = 'async';
    balao.append(img);
  }
  function navegarPelaResposta(destino) {
    if (!ativo || ocupado || revisao || lendoImagem || sessaoRecorte || offline || !sessao || sessao.trocaObrigatoria) return;
    const [tela, periodo] = destino;
    abrir(tela, tela === 'extrato' ? hoje() + ':' + hoje() : periodo);
  }
  function respostaConversacional(texto, informativa = false) {
    const { balao } = resposta(null);
    const p = elemento('p');
    for (const trecho of simonTrechosNavegacao(texto)) {
      if (!trecho.destino) {
        p.append(document.createTextNode(trecho.texto));
        continue;
      }
      const b = elemento('button', trecho.texto, 'simon-link-tela');
      b.type = 'button';
      b.title = 'Abrir ' + trecho.texto;
      b.setAttribute('aria-label', 'Abrir ' + trecho.texto);
      // Não usa data-go nem HTML do Gemini. Só o destino fixo acima.
      b.onclick = () => navegarPelaResposta(trecho.destino);
      linksConversa.push(b);
      grupo?.links.push(b);
      p.append(b);
    }
    balao.append(p);
    if (informativa) balao.append(elemento('small', 'Resposta informativa da IA. Nenhuma operação foi registrada.'));
    figurinha(balao);
    atualizar();
    rolar();
  }
  function consultaLink(b, rotulo, destino, grupoDono=grupo) {
    const link=elemento('button',rotulo,'simon-secundario simon-consulta-link');
    link.type='button';link.onclick=()=>navegarPelaResposta(destino);
    linksConversa.push(link);grupoDono?.links.push(link);b.append(link);
  }
  function consultaNumero(n) {
    if(!Number.isFinite(n))throw Error('O servidor não retornou todos os dados da consulta.');
    return n;
  }
  function consultaLista(d) {
    if(!Array.isArray(d))throw Error('O servidor não retornou uma lista válida.');
    return d;
  }
  function consultaSoma(d,chave) {
    return d.reduce((s,x)=>s+consultaNumero(x[chave]),0);
  }
  function consultaMoeda(n){return moeda(consultaNumero(n));}
  function consultaDiaAnterior(){
    const d=new Date(hoje()+'T12:00:00Z');d.setUTCDate(d.getUTCDate()-1);return d.toISOString().slice(0,10);
  }
  function consultaCab(b,titulo) {
    b.replaceChildren(elemento('h2',titulo,'simon-sucesso'));
    const dl=elemento('dl',null,'simon-dados');b.append(dl);return dl;
  }
  function finalizarConsulta(b) {
    b.append(elemento('small','Consulta ao Simon Águas · registros sincronizados.','simon-ajuda'));
    figurinha(b);atualizar();rolar();
  }
  function consultaLinhasAgrupadas(lista,valor) {
    const mapa=new Map();
    for(const x of lista){
      if(!Number.isSafeInteger(x.clienteId)||x.clienteId<=0||typeof x.nomeCliente!=='string')
        throw Error('Cadastro da consulta indisponível.');
      const anterior=mapa.get(x.clienteId);
      mapa.set(x.clienteId,{id:x.clienteId,nome:x.nomeCliente,valor:(anterior?.valor||0)+consultaNumero(x[valor])});
    }
    return [...mapa.values()].sort((a,b)=>b.valor-a.valor||a.nome.localeCompare(b.nome,'pt-BR'));
  }
  async function consultarClienteReal(c,b,assunto,grupoDono) {
    if(!Number.isSafeInteger(c.id)||c.id<=0)throw Error('Cliente inválido.');
    const id=c.id;
    // Revalida o cadastro no servidor; não confia em dados antigos da lista.
    const atual=await api('clientes/'+id);
    if(atual?.id!==id||atual.ativo!==true||typeof atual.nome!=='string')throw Error('Cliente não está disponível.');
    if(!ativo||!b.isConnected)return;
    if(assunto==='historico_cliente'){
      const vendas=consultaLista(await api('vendas?clienteId='+id));
      if(vendas.some(v=>v.clienteId!=null&&v.clienteId!==id))throw Error('Histórico retornado não corresponde ao cliente.');
      const lista=consultaCab(b,'Histórico · '+atual.nome);
      const ordenadas=vendas.slice().sort((a,z)=>Date.parse(z.dataVenda)-Date.parse(a.dataVenda)||z.id-a.id);
      if(!ordenadas.length)campoResumo(lista,'Vendas registradas','Nenhuma');
      for(const v of ordenadas.slice(0,5)){
        if(!Number.isSafeInteger(v.id)||!Number.isFinite(Date.parse(v.dataVenda)))throw Error('Venda inválida no histórico.');
        campoResumo(lista,'Venda #'+v.id,consultaMoeda(v.valorTotal)+' · '+new Date(v.dataVenda).toLocaleDateString('pt-BR',{timeZone:'America/Fortaleza'}));
      }
      if(ordenadas.length>5)b.append(elemento('small','Mostrando as 5 vendas mais recentes de '+ordenadas.length+'.'));
    }else{
      const [dividas,emprestimos]=await Promise.all([api('contasreceber?clienteId='+id),api('emprestimos?clienteId='+id)]);
      const contas=consultaLista(dividas),garrafas=consultaLista(emprestimos);
      if([...contas,...garrafas].some(x=>x.clienteId!=null&&x.clienteId!==id))throw Error('Consulta retornou dados de outro cliente.');
      if(contas.some(x=>!['Fiado','PixPendente'].includes(x.tipoPendencia)))throw Error('Tipo de pendência desconhecido.');
      const lista=consultaCab(b,'Situação de '+atual.nome);
      campoResumo(lista,'Total a receber',consultaMoeda(consultaSoma(contas,'saldoPendente')));
      campoResumo(lista,'Fiado',consultaMoeda(consultaSoma(contas.filter(x=>x.tipoPendencia==='Fiado'),'saldoPendente')));
      campoResumo(lista,'Pix pendente',consultaMoeda(consultaSoma(contas.filter(x=>x.tipoPendencia==='PixPendente'),'saldoPendente')));
      campoResumo(lista,'Garrafões emprestados',consultaSoma(garrafas,'saldo'));
      for(const e of garrafas.filter(x=>x.saldo>0).slice(0,5))campoResumo(lista,e.nomeProduto,e.saldo+' pendente(s)');
      if(garrafas.filter(x=>x.saldo>0).length>5)b.append(elemento('small','Confira os demais empréstimos na ficha.'));
    }
    consultaLink(b,'Ver ficha do cliente',['ficha',String(id)],grupoDono);
    finalizarConsulta(b);
  }
  async function escolherClienteConsulta(q,b,grupoDono) {
    const cadastro=consultaLista(await api('clientes')).filter(c=>c.ativo===true&&Number.isSafeInteger(c.id)&&c.id>0&&typeof c.nome==='string');
    const nome=simonNormalizarConsulta(q.cliente),tel=String(q.telefone||'').replace(/\D/g,'').replace(/^55(?=\d{10,11}$)/,'');
    const normalTel=c=>String(c.telefone||'').replace(/\D/g,'').replace(/^55(?=\d{10,11}$)/,'');
    const porNome=nome?cadastro.filter(c=>simonNormalizarConsulta(c.nome)===nome):[];
    const parciais=nome?cadastro.filter(c=>simonNormalizarConsulta(c.nome).split(' ').includes(nome)||simonNormalizarConsulta(c.nome).startsWith(nome+' ')):[];
    const porTel=tel?cadastro.filter(c=>normalTel(c)===tel):[];
    let candidatos=nome&&tel?porTel.filter(c=>porNome.includes(c)||parciais.includes(c)):tel?porTel:porNome.length?porNome:parciais;
    if(candidatos.length===1)return consultarClienteReal(candidatos[0],b,q.assunto,grupoDono);
    const conflito=!!(nome||tel)&&!candidatos.length;
    if(!candidatos.length)candidatos=cadastro;
    b.replaceChildren(elemento('h2','Escolha o cliente','simon-sucesso'),
      elemento('p',conflito?'Não encontrei um cadastro correspondente. Escolha na lista.':'Selecione o cadastro que deseja consultar.','simon-ajuda'));
    if(!candidatos.length){b.append(elemento('p','Nenhum cliente ativo.'));finalizarConsulta(b);return;}
    const seletor=elemento('select');seletor.setAttribute('aria-label','Cliente para consulta');
    const inicio=elemento('option','Selecione um cliente…');inicio.value='';seletor.append(inicio);
    for(const c of candidatos.slice().sort((a,z)=>a.nome.localeCompare(z.nome,'pt-BR'))){
      const o=elemento('option',c.nome+' · #'+c.id);o.value=String(c.id);seletor.append(o);
    }
    seletor.value='';
    const bot=elemento('button','Consultar cliente','simon-primario');
    bot.type='button';
    const msg=elemento('small','');
    bot.onclick=async()=>{
      if(!ativo||ocupado||offline||revisao||!b.isConnected)return;
      const c=candidatos.find(x=>String(x.id)===seletor.value);
      if(!c){msg.textContent='Selecione um cliente.';return;}
      bloquear(true);
      try{await consultarClienteReal(c,b,q.assunto,grupoDono);}
      catch(e){if(e.status===401||e.status===403)return login(e.message);b.replaceChildren(elemento('p','Não consegui consultar o cadastro. Envie a pergunta novamente.'));if(ativo)rolar();}
      finally{bloquear(false);}
    };
    linksConversa.push(bot,seletor);grupoDono?.links.push(bot,seletor);
    b.append(seletor,bot,msg);
    finalizarConsulta(b);
  }
  async function mostrarConsultaReal(q,b) {
    const dono=grupo;
    if(!q||!['financeiro','receber','emprestimos','estoque','entregas','cliente','historico_cliente'].includes(q.assunto))
      throw Error('Consulta não suportada.');
    if(q.assunto==='cliente'||q.assunto==='historico_cliente')return escolherClienteConsulta(q,b,dono);
    if(q.assunto==='financeiro'){
      const p=q.periodo||'diario';
      if(!['diario','semanal','mensal','ontem'].includes(p))throw Error('Período não suportado.');
      const dia=p==='ontem'?consultaDiaAnterior():null;
      const d=await api('relatorios/'+(dia?'periodo?'+new URLSearchParams({dataInicio:dia,dataFim:dia}):p));
      if(!d||typeof d!=='object')throw Error('Relatório indisponível.');
      const lista=consultaCab(b,'Financeiro · '+({diario:'hoje',semanal:'semana',mensal:'mês',ontem:'ontem'})[p]);
      campoResumo(lista,'Total vendido',consultaMoeda(d.totalVendido));
      campoResumo(lista,'Recebido',consultaMoeda(d.totalRecebido));
      campoResumo(lista,'Despesas',consultaMoeda(d.totalDespesas));
      campoResumo(lista,'Saldo de caixa',consultaMoeda(d.saldoCaixa));
      campoResumo(lista,'Lucro estimado',d.lucroEstimado==null?'Indisponível':consultaMoeda(d.lucroEstimado));
      if(d.lucroEstimado==null)b.append(elemento('small','Lucro depende dos custos registrados.'));
      consultaLink(b,'Abrir Financeiro',['financeiro',dia?'periodo:'+dia+':'+dia:p],dono);
    } else if(q.assunto==='receber'){
      const filtro=q.filtro||'todos';
      if(!['todos','pix','fiado'].includes(filtro))throw Error('Filtro inválido.');
      const todas=consultaLista(await api('contasreceber'));
      if(todas.some(x=>!['Fiado','PixPendente'].includes(x.tipoPendencia)))throw Error('Tipo de pendência desconhecido.');
      const contas=todas.filter(x=>consultaNumero(x.saldoPendente)>0&&(filtro==='todos'||x.tipoPendencia===(filtro==='pix'?'PixPendente':'Fiado')));
      const lista=consultaCab(b,filtro==='pix'?'Pix pendente':filtro==='fiado'?'Fiado em aberto':'A receber');
      campoResumo(lista,'Total pendente',consultaMoeda(consultaSoma(contas,'saldoPendente')));
      const agrupadas=consultaLinhasAgrupadas(contas,'saldoPendente');
      campoResumo(lista,'Clientes com pendência',agrupadas.length);
      for(const x of agrupadas.slice(0,8))campoResumo(lista,x.nome,consultaMoeda(x.valor));
      if(agrupadas.length>8)b.append(elemento('small','Mostrando 8 de '+agrupadas.length+' clientes.'));
      consultaLink(b,'Abrir A receber',['receber',filtro==='pix'?'PixPendente':filtro==='fiado'?'Fiado':'diario'],dono);
    } else if(q.assunto==='emprestimos'){
      const listaReal=consultaLista(await api('emprestimos')).filter(x=>consultaNumero(x.saldo)>0);
      const agrupadas=consultaLinhasAgrupadas(listaReal,'saldo');
      const lista=consultaCab(b,'Garrafões emprestados');
      campoResumo(lista,'Total em aberto',consultaSoma(listaReal,'saldo'));
      campoResumo(lista,'Clientes',agrupadas.length);
      for(const x of agrupadas.slice(0,8))campoResumo(lista,x.nome,x.valor+' garrafão(ões)');
      if(agrupadas.length>8)b.append(elemento('small','Mostrando 8 de '+agrupadas.length+' clientes.'));
      consultaLink(b,'Abrir garrafões emprestados',['garrafoes'],dono);
    } else if(q.assunto==='estoque'){
      const [produtos,movimentos]=await Promise.all([api('produtos'),api('estoque')]);
      const ativos=consultaLista(produtos).filter(p=>p.ativo===true),movs=consultaLista(movimentos);
      const lista=consultaCab(b,'Estoque registrado');
      for(const p of ativos){
        if(!Number.isSafeInteger(p.id)||typeof p.nome!=='string')throw Error('Produto inválido.');
        if(p.controlaEstoque!==true){campoResumo(lista,p.nome,'Sem controle de estoque');continue;}
        const saldo=movs.filter(m=>m.produtoId===p.id).reduce((s,m)=>s+(m.tipo==='Entrada'?consultaNumero(m.quantidade):m.tipo==='Saida'?-consultaNumero(m.quantidade):0),0);
        campoResumo(lista,p.nome,saldo+' garrafão(ões)');
      }
      if(!ativos.length)campoResumo(lista,'Produtos ativos','Nenhum');
      consultaLink(b,'Abrir Estoque e compras',['estoque'],dono);
    } else if(q.assunto==='entregas'){
      const listaReal=consultaLista(await api('entregas'));
      if(listaReal.some(e=>!e.venda||!Number.isSafeInteger(e.venda.id)))throw Error('Entregas indisponíveis.');
      const pendentes=listaReal.filter(e=>e.venda.entregaAcompanhada===true&&!e.venda.dataEntrega&&(!q.cliente||simonNormalizarConsulta(e.venda.nomeCliente).includes(simonNormalizarConsulta(q.cliente))));
      const lista=consultaCab(b,q.cliente?'Entregas pendentes · '+q.cliente:'Entregas pendentes');
      campoResumo(lista,'A entregar',pendentes.length);
      for(const e of pendentes.slice(0,8))campoResumo(lista,e.venda.nomeCliente||'Cliente não informado','Venda #'+e.venda.id);
      if(pendentes.length>8)b.append(elemento('small','Mostrando 8 de '+pendentes.length+' entregas.'));
      consultaLink(b,'Abrir entregas de hoje',['entregas'],dono);
    }
    finalizarConsulta(b);
  }

  function botao(texto, classe, acao) {
    const b = elemento('button', texto, classe);
    b.type = 'button';
    b.onclick = acao;
    controles.push(b);
    return b;
  }
  function campoResumo(lista, rotulo, valor) {
    const dt = elemento('dt', rotulo);
    const dd = elemento('dd', valor === null || valor === undefined || valor === '' ? 'Não informado' : valor);
    lista.append(dt, dd);
  }
  function rotulo(v) {
    const mapa = { troca: 'Troca', completo: 'Garrafão completo', garrafao_completo: 'Garrafão completo',
      entrega: 'Entrega', retirada: 'Retirada', pix: 'Pix', dinheiro: 'Dinheiro',
      prometido: 'Prometido', pago: 'Informado como pago', declarado_realizado: 'Declarado pelo cliente (a verificar)', fiado: 'Fiado', pendente: 'Pendente',
      nao_informado: 'Não informado' };
    return v == null || v === '' ? null : mapa[v] || String(v);
  }
  function desativarRevisao() {
    clearTimeout(temporizador);
    temporizador = null;
    for (const b of controles) b.disabled = true;
    controles = [];
    revisao = null;
  }
  async function descartarServidor(r) {
    if (!r || ['ocr','pendencia','despesa','compra','entrega','admin-edicao','admin-revisao'].includes(r.tipo)) return;
    if(['confirmacao-pendente','confirmacao-despesa','confirmacao-compra','confirmacao-entrega','confirmacao-admin'].includes(r.tipo))throw Error('Consulte a confirmação da operação antes de descartar.');
    if(r.tipo==='revisao-pendente'){
      try{await apiAssistente(rotaPendencia(r,'revisoes/'+r.id+'?versao='+r.versao),'DELETE');}
      catch(e){if(e.status!==404)throw e;}return;
    }
    if (r.tipo === 'confirmacao') throw Error('Consulte a confirmação da venda antes de descartar.');
    if (r.tipo === 'abertura') {
      try { validarComercial(r,await apiAssistente('rascunhos/'+r.id,'GET')); }
      catch(e) { if(e.status!==404) throw e; }
    }
    const rota = r.tipo === 'previa' ? 'previas/' + r.id : 'rascunhos/' + r.id + '?versao=' + (r.versao ?? 0);
    try { await apiAssistente(rota, 'DELETE'); }
    catch (e) { if (e.status !== 404) throw e; }
  }
  function removerAnexo() {
    fecharRecorte();
    geracao++;
    lendoImagem = false;
    selecionado = null;
    arquivo.value = '';
    miniatura.width = miniatura.height = 1;
    nomeArquivo.textContent = '';
    estadoAnexo.textContent = 'Pronta para extrair o texto no Simon Águas';
    recortar.innerHTML = icone('recortar') + ' Recortar';
    anexo.hidden = true;
  }
  function limparTudo() {
    desativarRevisao();
    removerAnexo();
    conversa.innerHTML = inicial;
    abertura = Array.from(conversa.children);
    linksConversa = [];
    campo.value = '';
    rascunhoImagem = false; campo.maxLength = 4000;
    turnos = [];
    grupo = null;
    historico = [];
    mensagemStatus();
    atualizar();
  }
  liberarAssistente = () => {
    const pendente = revisao;
    ativo = false;
    consultaCota++;
    limparTudo();
    // O servidor também expira prévias/revisões temporárias. Sem nova
    // chamada ao Gemini e sem cancelar operações comerciais persistidas.
    if (pendente && sessao && !offline) descartarServidor(pendente).catch(() => {});
  };
  pausarAssistente = () => {
    if (ocupado || lendoImagem || sessaoRecorte) {
      mensagemStatus('Aguarde o processamento ou encerre o recorte antes de mudar de tela.');
      return false;
    }
    const secao = conversa.closest('.simon-assistente');
    if (!secao || !liberarAssistente) return false;
    const liberar = liberarAssistente, pausar = pausarAssistente;
    const posicao = conversa.scrollTop;
    retornoAssistente = {
      usuario: sessao.usuario,
      descartar: liberar,
      restaurar() {
        main.replaceChildren(secao);
        ativo = true;
        liberarAssistente = liberar;
        pausarAssistente = pausar;
        atualizar();
        conversa.scrollTop = posicao;
        requestAnimationFrame(() => { if (ativo) conversa.scrollTop = posicao; });
        atualizarCota();
      }
    };
    consultaCota++;
    liberarAssistente = null;
    pausarAssistente = null;
    ativo = false;
    return true;
  };
  limpar.onclick = async () => {
    if (ocupado || !window.confirm('Limpar as mensagens e descartar a revisão temporária desta conversa?')) return;
    if (!revisao) { limparTudo(); return; }
    bloquear(true);
    try { await descartarServidor(revisao); limparTudo(); }
    catch (e) {
      if (e.status === 401) return login(e.message);
      mensagemStatus(e.message + ' A revisão continua aberta; tente descartá-la novamente.');
    } finally { bloquear(false); }
  };
  anexar.onclick = escolher.onclick = () => { if (!ocupado && !revisao) arquivo.click(); };
  remover.onclick = () => { removerAnexo(); mensagemStatus(); atualizar(); };
  campo.oninput = atualizar;

  arquivo.onchange = async () => {
    const f = arquivo.files?.[0];
    if (!f || ocupado || revisao) return;
    if (!['image/jpeg', 'image/png', 'image/webp'].includes(f.type)) {
      arquivo.value = '';
      mensagemStatus('Escolha uma imagem JPG, PNG ou WebP.');
      return;
    }
    if (f.size <= 0 || f.size > simonLimiteArquivo) {
      arquivo.value = '';
      mensagemStatus('A imagem deve ter até 20 MB e não pode estar vazia.');
      return;
    }
    removerAnexo();
    const atual = geracao;
    lendoImagem = true;
    mensagemStatus('Preparando imagem…');
    atualizar();
    let bitmap;
    try {
      bitmap = await createImageBitmap(f);
      if (!ativo || atual !== geracao) return;
      simonFaixasImagem(bitmap.width, bitmap.height, f.size);
      const escala = Math.min(1, 960 / Math.max(bitmap.width, bitmap.height));
      miniatura.width = Math.max(1, Math.round(bitmap.width * escala));
      miniatura.height = Math.max(1, Math.round(bitmap.height * escala));
      miniatura.getContext('2d').drawImage(bitmap, 0, 0, miniatura.width, miniatura.height);
      selecionado = { nome: f.name, arquivo: f, original: f, recorte: null };
      nomeArquivo.textContent = f.name;
      anexo.hidden = false;
      mensagemStatus();
    } catch (e) {
      if (ativo && atual === geracao) mensagemStatus(e?.message?.includes('Imagem muito grande') || e?.message?.includes('Print muito longo') ? e.message : 'Não consegui abrir a imagem. Escolha outro arquivo.');
    } finally {
      bitmap?.close();
      if (ativo && atual === geracao) { lendoImagem = false; atualizar(); }
    }
  };

  async function cancelarRevisao(r, editar = false) {
    if (ocupado || revisao !== r) return;
    bloquear(true);
    try {
      await descartarServidor(r);
      desativarRevisao();
      if (r.editor) r.editor.disabled = true;
      r.acoes.replaceChildren(elemento('small', 'Revisão descartada.'));
      if (editar) { recuperarTexto(r); }
      mensagemStatus();
    } catch (e) {
      if (e.status === 401) return login(e.message);
      mensagemStatus(e.message + ' Tente descartar novamente.');
    } finally {
      bloquear(false);
      if (ativo && editar && !revisao) campo.focus();
    }
  }

  function recuperarTexto(r) {
    rascunhoImagem = !!r.imagem;
    campo.maxLength = rascunhoImagem ? simonLimiteTextoOcr : 4000;
    campo.value = r.texto;
    if (rascunhoImagem) historico = [];
  }

  // Memória transitória de mensagens do usuário, nunca armazenada no
  // navegador em disco. O servidor reprotege todo o conjunto a cada prévia.
  function memoriaPara(texto, imagem) {
    if (imagem) return [];
    const anteriores = historico.slice(-4);
    while (anteriores.length && anteriores.reduce((n, m) => n + m.length, texto.length) > 8000)
      anteriores.shift();
    return anteriores;
  }
  function lembrar(anteriores, texto) {
    historico = [...anteriores, texto].slice(-4);
    while (historico.length > 1 && historico.reduce((n, m) => n + m.length, 0) > 8000)
      historico.shift();
  }
  function conferirPrevia(d) {
    const expira = Date.parse(d?.expiraEm);
    if (d?.tipo !== 'previa' || !simonId(d?.previaId) || d.somenteRevisao !== true ||
        d.precisaAutorizar !== true || !Number.isFinite(expira) ||
        typeof d.textoParaEnviar !== 'string' || !d.textoParaEnviar.trim() || !Array.isArray(d.dadosLocais))
      throw Error('A API não retornou uma prévia autorizável.');
    return expira;
  }
  function mostrarPrevia(d, texto, anteriores = [], imagem = false) {
    const expira = conferirPrevia(d);
    const { balao } = resposta(null, 'simon-cartao simon-previa-compacta');
    const r = { tipo: 'previa', id: d.previaId, expira, texto, anteriores, imagem, balao, textoEnvio: d.textoParaEnviar };
    revisao = r;
    balao.append(elemento('h2', 'Conferir envio ao Gemini', 'simon-cartao-titulo'));
    balao.append(elemento('p', 'Confira o texto abaixo. Remova dados pessoais ou confidenciais que não foram protegidos.', 'simon-ajuda'));
    balao.append(elemento('p', d.textoParaEnviar, 'simon-texto-comercial'));
    if (d.dadosLocais.length) {
      const detalhes = elemento('details', null, 'simon-detalhes');
      detalhes.append(elemento('summary', 'Dados protegidos que permanecem no Simon Águas (' + d.dadosLocais.length + ')'));
      const dados = elemento('dl', null, 'simon-dados');
      for (const x of d.dadosLocais) campoResumo(dados, x.identificador, x.valorOriginal);
      detalhes.append(dados);
      balao.append(detalhes);
    }
    if (anteriores.length) balao.append(elemento('small', 'Inclui ' + anteriores.length + ' mensagem(ns) anteriores.'));
    balao.append(elemento('small', 'O envio pode consumir cota. Nenhuma operação será registrada.'));
    const validade = elemento('small', 'Válida até ' + new Date(expira).toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit', timeZone: 'America/Fortaleza' }) + '.', 'simon-validade');
    balao.append(validade);
    r.acoes = elemento('div', null, 'simon-acoes');
    r.autorizar = botao('Autorizar interpretação', 'simon-primario', () => interpretar(r));
    r.acoes.append(r.autorizar, botao('Editar mensagem', 'simon-secundario', () => cancelarRevisao(r, true)),
      botao('Descartar', 'simon-secundario', () => cancelarRevisao(r)));
    if (anteriores.length) r.acoes.append(botao('Sem contexto anterior', 'simon-secundario', async () => {
      if (ocupado || revisao !== r) return;
      // Descarta a prévia no servidor; não reutiliza a autorização.
      await cancelarRevisao(r, true);
      if (!revisao) historico = [];
    }));
    balao.append(r.acoes);
    temporizador = setTimeout(() => {
      if (revisao !== r) return;
      validade.textContent = 'Prévia expirada. Edite a mensagem para criar outra.';
      if (ativo) atualizar();
    }, Math.max(0, Math.min(expira - Date.now() + 10, 2147483647)));
    atualizar();
    rolar();
  }

  function recolherPrevia(r, estado) {
    const detalhes = elemento('details', null, 'simon-detalhes');
    detalhes.append(elemento('summary', estado + ' · Ver texto enviado'),
      elemento('p', r.textoEnvio, 'simon-texto-comercial'));
    r.balao.className = 'simon-balao simon-cartao simon-previa-encerrada';
    r.balao.replaceChildren(detalhes);
  }

  async function prepararContexto(texto, imagem = false) {
    const anteriores = memoriaPara(texto, imagem);
    const d = await apiAssistente('contexto/previas', 'POST', { texto, historico: anteriores, imagem });
    return {d, anteriores};
  }

  async function interpretar(r) {
    if (!ativo || ocupado || revisao !== r || Date.now() >= r.expira || offline) {
      if (offline) mensagemStatus('Conecte-se para interpretar. Nenhuma chamada foi iniciada.');
      return;
    }
    bloquear(true);
    // Consumir apenas uma vez. Mesmo se a conexão cair, nunca repetir
    // automaticamente uma autorização possivelmente já utilizada.
    desativarRevisao();
    r.acoes.replaceChildren(elemento('small', 'Autorização enviada. Interpretando…'));
    const progresso = resposta('Estou analisando sua mensagem…');
    try {
      const d = await apiAssistente('contexto/previas/' + r.id + '/interpretar', 'POST', { autorizado: true }, 120000);
      if (!ativo) return;
      if (d?.somenteRevisao !== true) throw Error('A API não retornou uma resposta válida.');
      if(d.tipo==='administracao'){
        recolherPrevia(r,'Interpretação autorizada');progresso.linha.remove();historico=[];
        await mostrarAdministracaoContextual(d.administracao);
      } else if(d.tipo==='consulta'){
        recolherPrevia(r,'Interpretação autorizada');historico=[];progresso.balao.className='simon-balao simon-cartao';
        try{await mostrarConsultaReal(d.consulta,progresso.balao);}
        catch(e){if(e.status===401||e.status===403)return login(e.message);progresso.balao.replaceChildren(elemento('p','Não consegui consultar os dados do sistema. '+e.message));}
      } else if (['conversa', 'esclarecer'].includes(d.tipo)) {
        if (typeof d.resposta !== 'string' || !d.resposta.trim()) throw Error('Resposta inválida.');
        recolherPrevia(r, 'Envio autorizado');
        progresso.linha.remove();
        respostaConversacional(d.resposta, true);
        if (r.imagem && r.texto.length > 4000) historico = []; else lembrar(r.anteriores, r.texto);
      } else if (d.tipo === 'entrega') {
        if(r.imagem||!d.entrega||typeof d.entrega!=='object'||Array.isArray(d.entrega))throw Error('Entrega inválida.');
        recolherPrevia(r,'Interpretação autorizada');progresso.linha.remove();historico=[];
        await mostrarEntrega(d.entrega);
      } else if (d.tipo === 'compra') {
        if(!d.compra||typeof d.compra!=='object'||Array.isArray(d.compra))throw Error('Compra inválida.');
        recolherPrevia(r,'Interpretação autorizada');progresso.linha.remove();historico=[];
        await mostrarCompra(d.compra,r.imagem);
      } else if (d.tipo === 'despesa') {
        if (!d.despesa || typeof d.despesa !== 'object' || Array.isArray(d.despesa)) throw Error('Despesa inválida.');
        recolherPrevia(r,'Interpretação autorizada');progresso.linha.remove();historico=[];
        await mostrarDespesa(d.despesa,r.texto,r.imagem);
      } else if (['quitacao','devolucao'].includes(d.tipo)) {
        if(d.pedido?.intencao!==(d.tipo==='quitacao'?'informar_pagamento':'devolver_garrafao')) throw Error('Operação inválida.');
        recolherPrevia(r,'Interpretação autorizada');progresso.linha.remove();historico=[];
        await mostrarOperacaoPendente(d);
      } else {
        if (d.tipo !== 'pedido' || !simonId(d.interpretacaoId) || d.pedido?.intencao !== 'registrar_venda' ||
            !Array.isArray(d.pedido.itens) || !d.pedido.itens.length) throw Error('A API não retornou uma interpretação válida.');
        recolherPrevia(r, 'Interpretação autorizada');
        progresso.linha.remove();
        const textoCompleto = [...r.anteriores, r.texto].join('\n');
        historico = []; // Nunca reaproveita um pedido em revisão como outro pedido.
        await mostrarInterpretacao(d, textoCompleto.length <= 4000 ? textoCompleto : r.texto, r.imagem);
      }
    } catch (e) {
      if (e.status === 401) return login(e.message);
      if (ativo) {
        r.acoes.replaceChildren(elemento('small', 'Prévia encerrada. Não será reutilizada.'));
        progresso.balao.replaceChildren(elemento('p', e.message), elemento('small',
          'A tela não reenviou automaticamente. Tentativas do provedor podem consumir cota. O texto foi recuperado para você revisar.'));
        recuperarTexto(r);
      }
    } finally { bloquear(false); if (ativo) { rolar(); atualizarCota(); } }
  }

  async function mostrarInterpretacao(d, texto, imagem = false) {
    const { balao } = resposta('Pedido identificado. Vou conferir o cliente e preparar a venda.', 'simon-cartao simon-formulario-pedido');
    const r = { tipo: 'interpretacao', id: d.interpretacaoId, texto, imagem, balao };
    revisao = r;
    atualizar();
    try { await abrirComercial(r); }
    catch(e) {
      if (e.status === 401) return login(e.message);
      montarErroAbertura(r,e.message);
    }
  }

  // Revisão comercial usa apenas os endpoints já autorizados do Simon Águas.
  // Não há chamadas ao Gemini nem registro a partir de respostas da IA.
  function validarComercial(r,d) {
    if (d?.rascunhoId !== r.id || !Number.isSafeInteger(d.versao) || d.versao < 1 ||
        !d.rascunho || !Array.isArray(d.rascunho.itens) ||
        !d.revisao || !Array.isArray(d.revisao.itens) || !Array.isArray(d.revisao.pendencias) ||
        d.somenteRevisao !== true) throw Error('Revisão comercial inválida.');
    if(r.tipo==='comercial'&&r.versao>d.versao)throw Error('Versão de revisão desatualizada.');
    r.tipo = 'comercial'; r.versao = d.versao; r.comercial = d; mensagemStatus();
  }
  function redefinirCartao(r) {
    if (r.controles) {
      for (const c of r.controles) c.disabled = true;
      controles = controles.filter(c => !r.controles.includes(c));
    }
    r.balao.replaceChildren();
    return controles.length;
  }
  function finalizarCartao(r,inicio) {
    r.controles = controles.slice(inicio);
    atualizar(); rolar();
  }
  async function acaoComercial(r,status,fn) {
    if (!ativo || ocupado || revisao !== r || offline) {
      if (offline) status.textContent = 'Conecte-se para continuar.';
      return;
    }
    bloquear(true);
    status.textContent = 'Conferindo no Simon Águas…';
    try { await fn(); }
    catch(e) {
      if (e.status === 401) return login(e.message);
      status.textContent = e.message;
    } finally { bloquear(false); }
  }
  async function abrirComercial(r) {
    let d;
    // O POST abre uma revisão, não uma venda. GET recupera inclusive abertura já efetuada.
    try { d = await apiAssistente('rascunhos','POST',{interpretacaoId:r.id}); }
    catch(e) {
      if (e.status === 401) throw e;
      d = await apiAssistente('rascunhos/'+r.id,'GET');
    }
    validarComercial(r,d);
    // Renderiza antes de consultar catálogo, preservando a versão para descarte/recuperação.
    montarClienteComercial(r);
  }
  function montarErroAbertura(r,erro) {
    const inicio=redefinirCartao(r),b=r.balao;
    r.tipo='abertura';
    b.append(elemento('h2','Revisão comercial indisponível'),elemento('small','Nenhuma venda foi enviada.'));
    const status=elemento('p',erro,'simon-ajuda');b.append(status);
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao('Retomar revisão comercial','simon-primario',()=>acaoComercial(r,status,()=>abrirComercial(r))),
      botao('Cancelar pedido','simon-secundario',()=>cancelarRevisao(r)));
    b.append(r.acoes);finalizarCartao(r,inicio);
  }
  async function carregarCatalogo(r) {
    const d = await apiAssistente('catalogo','GET');
    const lista = Array.isArray(d) ? d : d?.produtos;
    if (!Array.isArray(lista) || !lista.length ||
        lista.some(p=>!Number.isSafeInteger(p.id)||p.id<=0||typeof p.nome!=='string'||
          !Number.isFinite(p.precoTroca)||p.precoTroca<=0||
          (p.precoCompleto!=null&&(!Number.isFinite(p.precoCompleto)||p.precoCompleto<=0))))
      throw Error('Catálogo indisponível. Confira os produtos cadastrados.');
    r.catalogo=lista;
  }
  // A lista é consultada somente no servidor do Simon, nunca no Gemini.
  function montarListaClientes(r, destino, status, escolher) {
    const painel=elemento('div',null,'simon-lista-clientes');
    painel.hidden=true; destino.append(painel);
    return botao('Ver clientes cadastrados','simon-secundario',()=>acaoComercial(r,status,async()=>{
      if(!painel.hidden){painel.hidden=true;status.textContent='';return;}
      const dados=await api('clientes');
      if(!Array.isArray(dados))throw Error('Lista de clientes indisponível.');
      const lista=dados.filter(c=>c.ativo===true&&Number.isSafeInteger(c.id)&&c.id>0&&typeof c.nome==='string')
        .sort((a,b)=>a.nome.localeCompare(b.nome,'pt-BR'));
      painel.replaceChildren();painel.hidden=false;
      if(!lista.length){painel.append(elemento('small','Nenhum cliente ativo cadastrado.'));status.textContent='';return;}
      const sel=elemento('select');sel.setAttribute('aria-label','Clientes cadastrados');
      const vazio=elemento('option','Selecione um cliente…');vazio.value='';sel.append(vazio);
      for(const c of lista){
        const ultimos=String(c.telefone||'').replace(/\D/g,'').slice(-4);
        const o=elemento('option',c.nome+(ultimos?' · •••• '+ultimos:'')+' · #'+c.id);o.value=String(c.id);sel.append(o);
      }
      sel.value='';controles.push(sel);r.controles.push(sel);
      const usar=botao('Usar cliente selecionado','simon-primario',()=>acaoComercial(r,status,async()=>{
        const c=lista.find(x=>String(x.id)===sel.value);
        if(!c)throw Error('Escolha um cliente na lista.');
        await escolher(c);
      }));
      r.controles.push(usar);painel.append(sel,usar);status.textContent='';
    }));
  }
  async function confirmarClienteComercial(r,c) {
    const atual=await apiAssistente('clientes/confirmar','POST',{rascunhoId:r.id,versao:r.versao,clienteId:c.id,confirmado:true});
    validarComercial(r,atual);
    if(atual.rascunho.cliente?.id!==c.id)throw Error('Cliente não confirmado.');
    r.edicaoHumana=false;r.dadosConferidos=null;
    montarClienteComercial(r);
    try{await carregarCatalogo(r);montarVendaComercial(r);}
    catch(e){if(e.status===401)throw e;mensagemStatus(e.message+' Use Continuar revisão para tentar novamente.');}
  }
  async function buscarClienteComercial(r,n,t) {
    if(!n&&!t)throw Error('Informe nome ou telefone para buscar.');
    const atual=await apiAssistente('clientes/buscar','POST',{rascunhoId:r.id,versao:r.versao,nome:n||null,telefone:t||null});
    validarComercial(r,atual);r.buscaNome=n;r.buscaTel=t;r.edicaoHumana=false;r.dadosConferidos=null;
    return atual;
  }
  function montarClienteComercial(r) {
    const inicio=redefinirCartao(r), d=r.comercial, b=r.balao, p=d.pedido||{};
    b.append(elemento('h2','Conferir cliente','simon-sucesso'),
      elemento('p','Escolha um cadastro real antes de revisar a venda.','simon-ajuda'));
    const status=elemento('p','','simon-ajuda'); status.setAttribute('role','status');
    const campos=elemento('div',null,'simon-campos-pedido');
    const input=(rotulo,valor,max)=>{
      const l=elemento('label',null,'simon-campo-pedido simon-campo-inteiro');
      const c=elemento('input'); c.value=valor||''; c.maxLength=max; c.setAttribute('aria-label',rotulo);
      l.append(elemento('span',rotulo),c); campos.append(l); controles.push(c); return c;
    };
    const nome=input('Buscar nome',r.buscaNome??p.cliente,100);
    const tel=input('Buscar telefone',r.buscaTel??p.telefone,40);
    b.append(campos);
    const atalhos=elemento('div',null,'simon-busca-acoes');
    const lista=elemento('div');
    atalhos.append(botao('Buscar cliente','simon-primario',()=>acaoComercial(r,status,async()=>{
      await buscarClienteComercial(r,nome.value.trim(),tel.value.trim());
      montarClienteComercial(r);
    })),montarListaClientes(r,lista,status,async c=>{
      const atual=await buscarClienteComercial(r,c.nome,(/^\d{10,11}$/.test(String(c.telefone||'').replace(/\D/g,''))||/^55\d{10,11}$/.test(String(c.telefone||'').replace(/\D/g,'')))?c.telefone:'');
      if(!atual.busca?.candidatos?.some(x=>x.id===c.id&&x.ativo===true)){
        montarClienteComercial(r);mensagemStatus('Confira o cadastro encontrado antes de continuar.');return;
      }
      montarClienteComercial(r);
      await confirmarClienteComercial(r,c);
    }));
    b.append(atalhos,lista);
    if (d.rascunho.cliente) {
      b.append(elemento('p','Cliente confirmado: '+d.rascunho.cliente.nome));
      b.append(botao('Continuar revisão','simon-primario',()=>acaoComercial(r,status,async()=>{
        await carregarCatalogo(r); montarVendaComercial(r);
      })));
    } else {
      const busca=d.busca;
      if(busca?.mensagem) b.append(elemento('small',busca.mensagem));
      for(const c of (busca?.candidatos||[])) {
        if(!Number.isSafeInteger(c.id)||c.id<=0||c.ativo!==true) continue;
        const linha=elemento('div',null,'simon-cliente-candidato');
        linha.append(elemento('strong',c.nome),elemento('small',c.telefoneMascarado||'Telefone não informado'));
        linha.append(botao('Selecionar '+c.nome,'simon-secundario',()=>acaoComercial(r,status,async()=>{
          await confirmarClienteComercial(r,c);
        })));
        b.append(linha);
      }
      b.append(elemento('small','Se não encontrar o cliente, cadastre-o na aba Clientes e volte para buscar novamente.'));
    }
    b.append(status);
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao('Atualizar revisão','simon-secundario',()=>acaoComercial(r,status,async()=>{
      validarComercial(r,await apiAssistente('rascunhos/'+r.id,'GET')); montarClienteComercial(r);
    })),botao('Cancelar pedido','simon-secundario',()=>cancelarRevisao(r)));
    b.append(r.acoes); finalizarCartao(r,inicio);
  }
  function modoVenda(v) {
    const n=String(v??'').toLowerCase().replaceAll('_','');
    return n==='1'||n==='troca'?'1':n==='2'||n==='garrafaocompleto'||n==='completo'?'2':'';
  }
  function modoPagamento(v) {
    const n=String(v??'').toLowerCase();
    return ({dinheirorecebido:'1',pixrecebido:'2',fiado:'3',pixpendente:'4'})[n]||(['1','2','3','4'].includes(n)?n:'');
  }
  function dataPrometida(previsao) {
    const t=String(previsao||'').trim().toLowerCase();
    if(t==='hoje') return hoje();
    if(t==='amanhã'||t==='amanha') {
      const d=new Date(hoje()+'T12:00:00Z'); d.setUTCDate(d.getUTCDate()+1); return d.toISOString().slice(0,10);
    }
    return /^\d{4}-\d{2}-\d{2}$/.test(t)&&t>=hoje()?t:'';
  }
  function montarVendaComercial(r) {
    const inicio=redefinirCartao(r), d=r.comercial, p=d.pedido||{}, v=d.rascunho, b=r.balao;
    if(!v.cliente) { montarClienteComercial(r); return; }
    b.append(elemento('h2','Revisão de venda','simon-sucesso'),elemento('strong',v.cliente.nome));
    const campos=elemento('div',null,'simon-campos-pedido');
    const status=elemento('p','','simon-ajuda');status.setAttribute('role','status');
    function campoComercial(rotulo,valor,op={}) {
      const l=elemento('label',null,'simon-campo-pedido'+(op.inteiro?' simon-campo-inteiro':''));
      const c=elemento(op.opcoes?'select':'input');c.setAttribute('aria-label',rotulo);
      if(op.opcoes) {
        for(const [k,t] of [['','Selecionar…'],...op.opcoes]) { const o=elemento('option',t);o.value=String(k);c.append(o); }
      } else {
        c.type=op.tipo||'text'; if(op.max!=null)c.max=op.max;
        if(op.min!=null)c.min=op.min; if(op.step)c.step=op.step;
        if(op.maxLength)c.maxLength=op.maxLength;
      }
      c.value=valor==null?'':String(valor);
      l.append(elemento('span',rotulo),c);campos.append(l);controles.push(c);
      return {c,l};
    }
    function linhaTitulo(t){campos.append(elemento('h3',t));}
    const entrega=campoComercial('Recebimento',v.entrega===true?'entrega':v.entrega===false?'retirada':p.modalidadeRecebimento,{opcoes:[['entrega','Entrega'],['retirada','Retirada']]}).c;
    const enderecoCampo=campoComercial('Endereço de entrega',v.endereco||p.endereco||v.cliente.endereco,{inteiro:true,maxLength:250});
    const endereco=enderecoCampo.c;
    entrega.onchange=()=>{enderecoCampo.l.hidden=entrega.value==='retirada';};entrega.onchange();
    const linhas=[];
    let atualizarTotal=()=>{};
    const catalogo=r.catalogo;
    const itens=v.itens.length?v.itens:(p.itens||[]);
    for(const [i,item] of itens.entries()) {
      linhaTitulo('Produto '+(i+1));
      const original=p.itens?.[i]||{};
      const sugestao=d.sugestoesIniciais?.itens?.[i];
      const id=item.produtoId??sugestao?.produtoId??catalogo.find(x=>x.nome.toLocaleLowerCase('pt-BR')===String(original.produto||'').toLocaleLowerCase('pt-BR'))?.id;
      const prod=campoComercial('Produto '+(i+1),id,{inteiro:true,opcoes:catalogo.map(x=>[x.id,x.nome])}).c;
      const qtd=campoComercial('Quantidade '+(i+1),item.quantidade??original.quantidade,{tipo:'number',min:1,max:100,step:'1'}).c;
      const mod=campoComercial('Modalidade '+(i+1),modoVenda(item.modalidade??original.tipoVenda),{opcoes:[[1,'Troca'],[2,'Garrafão completo']]}).c;
      const negociado=campoComercial('Preço negociado (R$) '+(i+1),item.precoNegociado,{tipo:'number',min:.01,max:9999999999.99,step:'.01'});
      // Sugestão editável; não é comprovação do recebimento físico.
      const vazio=campoComercial('Vazios recebidos '+(i+1),null,{tipo:'number',min:0,max:100,step:'1'});
      const guardado=v.vaziosPorProduto?.find(x=>x.produtoId===id)?.quantidade;
      if(guardado!=null&&r.edicaoHumana) vazio.c.value=String(guardado);
      else if(itens.filter(x=>modoVenda(x.modalidade)==='1').length===1&&modoVenda(item.modalidade)==='1'&&v.vaziosDevolvidos!=null&&r.edicaoHumana) vazio.c.value=String(v.vaziosDevolvidos);
      let vazioManual=r.edicaoHumana&&vazio.c.value!==''&&(r.vaziosManuais?.[i]??(Number(vazio.c.value)!==Number(qtd.value)));
      // Quando existe informação explícita de vazios para uma única troca, preserve-a.
      if(!r.edicaoHumana&&itens.length===1&&Number.isInteger(d.vaziosDeclarados)&&d.vaziosDeclarados>=0&&d.vaziosDeclarados<=Number(qtd.value)){
        vazio.c.value=String(d.vaziosDeclarados);vazioManual=d.vaziosDeclarados!==Number(qtd.value);
      }
      (r.vaziosManuais??=[])[i]=vazioManual;
      function sugerirVazios(){
        if(mod.value!=='1'){vazio.c.value=mod.value==='2'?'0':'';return;}
        if(!vazioManual)vazio.c.value=qtd.value;
      }
      const atualizarLinha=(mudou=false)=>{
        const produto=catalogo.find(x=>String(x.id)===prod.value);
        negociado.l.hidden=!(mod.value==='2'&&produto&&produto.precoCompleto==null);
        vazio.l.hidden=mod.value!=='1';
        if(mudou) { vazioManual=false; (r.vaziosManuais??=[])[i]=false; negociado.c.value=''; }
        sugerirVazios();atualizarTotal();
      };
      vazio.c.oninput=()=>{vazioManual=true;(r.vaziosManuais??=[])[i]=true;};
      qtd.oninput=()=>{sugerirVazios();atualizarTotal();};
      negociado.c.oninput=()=>atualizarTotal();
      prod.onchange=mod.onchange=()=>atualizarLinha(true);atualizarLinha();
      linhas.push({prod,qtd,mod,negociado,vazio});
    }
    linhaTitulo('Pagamento');
    let pg=modoPagamento(v.pagamento);
    // Uma sugestão nunca comprova recebimento. Pagamento prometido não é recebido.
    if(!r.edicaoHumana) pg=p.formaPagamento==='pix'&&p.situacaoPagamento==='prometido'?'4':p.formaPagamento==='fiado'?'3':
      p.situacaoPagamento==='declarado_realizado'?(p.formaPagamento==='dinheiro'?'1':p.formaPagamento==='pix'?'2':''):'';
    const pagamento=campoComercial('Forma real',pg,{inteiro:true,opcoes:[[1,'Dinheiro recebido'],[2,'Pix recebido (conferido)'],[3,'Fiado'],[4,'Pix pendente']]}).c;
    const recebido=campoComercial('Valor recebido (R$)',r.edicaoHumana?v.valorRecebidoConfirmado:null,{tipo:'number',min:.01,max:9999999999.99,step:'.01'});
    const prazo=campoComercial('Vencimento combinado',v.vencimento||dataPrometida(p.previsaoPagamento),{tipo:'date',min:hoje()});
    let recebidoManual=r.edicaoHumana&&recebido.c.value!=='';
    const totalEstimado=elemento('small','');
    atualizarTotal=()=>{
      let centavos=0, valido=linhas.length>0;
      for(const l of linhas){
        const prod=catalogo.find(x=>String(x.id)===l.prod.value),q=Number(l.qtd.value);
        const preco=l.mod.value==='1'?prod?.precoTroca:l.mod.value==='2'?(prod?.precoCompleto??Number(l.negociado.c.value)):null;
        if(!Number.isInteger(q)||q<1||q>100||!Number.isFinite(preco)||preco<=0){valido=false;break;}
        centavos+=q*Math.round(preco*100);
      }
      valido=valido&&Number.isSafeInteger(centavos)&&centavos<=999999999999;
      totalEstimado.textContent=valido?'Total sugerido: '+moeda(centavos/100):'Total a conferir';
      if(!recebidoManual)recebido.c.value=valido&&['1','2'].includes(pagamento.value)?(centavos/100).toFixed(2):'';
    };
    recebido.c.oninput=()=>{recebidoManual=true;};
    function atualizarPagamento(){recebido.l.hidden=!['1','2'].includes(pagamento.value);prazo.l.hidden=!['3','4'].includes(pagamento.value);atualizarTotal();}
    pagamento.onchange=()=>{recebidoManual=false;atualizarPagamento();};atualizarPagamento();
    campos.append(totalEstimado);
    if(!pg&&['dinheiro','pix'].includes(p.formaPagamento)){
      const forma=p.formaPagamento==='pix'?'Pix':'Dinheiro';
      campos.append(elemento('small','Forma sugerida: '+forma+'. Só use recebido se já conferiu o pagamento.'));
      const usar=botao('Usar '+forma+' recebido','simon-secundario',()=>{
        if(!ativo||ocupado||revisao!==r||offline)return;
        pagamento.value=p.formaPagamento==='pix'?'2':'1';pagamento.onchange();
      });
      campos.append(usar);
    }
    b.append(campos);
    if(d.vaziosDeclarados!=null)b.append(elemento('small','Vazios interpretados na mensagem: '+d.vaziosDeclarados+'. Confira os efetivamente recebidos; a sugestão acompanha a quantidade quando for troca integral.'));
    b.append(elemento('small','Confira os vazios sugeridos e o pagamento efetivamente recebido. O sistema aceita somente recebimento integral; para pendências use Fiado ou Pix pendente.'));
    b.append(status);
    r.acoes=elemento('div',null,'simon-acoes');
    function lerDados() {
      if(!['entrega','retirada'].includes(entrega.value))throw Error('Informe entrega ou retirada.');
      if(entrega.value==='entrega'&&!endereco.value.trim())throw Error('Informe o endereço de entrega.');
      if(!['1','2','3','4'].includes(pagamento.value))throw Error('Confirme a forma real de pagamento.');
      const parse=(c,min,max,nome,inteiro=true)=>{
        const s=String(c.value??'').trim(),n=Number(s);
        if(!s||!Number.isFinite(n)||n<min||n>max||(inteiro&&!Number.isInteger(n))||(!inteiro&&Math.abs(n*100-Math.round(n*100))>1e-5))throw Error('Confira '+nome+'.');
        return n;
      };
      const ids=new Set(), vazios=[], lista=[];
      for(const l of linhas) {
        const produtoId=Number(l.prod.value),produto=catalogo.find(x=>x.id===produtoId), modalidade=Number(l.mod.value);
        if(!produto||![1,2].includes(modalidade))throw Error('Selecione produto e modalidade de cada item.');
        const chave=produtoId+':'+modalidade;
        if(ids.has(chave))throw Error('O mesmo produto/modalidade está repetido. Ajuste as quantidades antes da revisão.');
        ids.add(chave);
        const quantidade=parse(l.qtd,1,100,'a quantidade');
        const precoNegociado=modalidade===2&&produto.precoCompleto==null?parse(l.negociado.c,.01,9999999999.99,'o preço negociado',false):null;
        if(modalidade===1)vazios.push({produtoId,quantidade:parse(l.vazio.c,0,quantidade,'os vazios recebidos')});
        lista.push({produtoId,quantidade,modalidade,precoNegociado});
      }
      const pag=Number(pagamento.value);
      const vencimento=[3,4].includes(pag)?prazo.c.value||null:null;
      if(pag===3&&!vencimento)throw Error('Informe o vencimento do fiado.');
      if(vencimento&&vencimento<hoje())throw Error('Confira o vencimento.');
      return {versao:r.versao,entrega:entrega.value==='entrega',recebimentoConfirmado:true,endereco:entrega.value==='entrega'?endereco.value.trim():null,
        pagamento:pag,valorRecebidoConfirmado:[1,2].includes(pag)?parse(recebido.c,.01,9999999999.99,'o valor recebido',false):null,
        vencimento,itens:lista,vaziosDevolvidos:vazios.reduce((a,x)=>a+x.quantidade,0),vaziosPorProduto:vazios.length>1?vazios:null};
    }
    r.acoes.append(botao('Calcular e revisar','simon-primario',()=>acaoComercial(r,status,async()=>{
      const dados=lerDados();
      const atual=await apiAssistente('rascunhos/'+r.id,'PUT',dados);
      validarComercial(r,atual); r.edicaoHumana=true; r.dadosConferidos=dados;
      montarResumoVenda(r,false);
    })),botao('Trocar cliente','simon-secundario',()=>montarClienteComercial(r)),
      botao('Cancelar pedido','simon-secundario',()=>cancelarRevisao(r)));
    b.append(r.acoes);finalizarCartao(r,inicio);
  }
  function resumoPrecos(d,dados) {
    const itens=d.revisao.itens;
    if(d.rascunho.itens.length!==dados.itens.length||d.rascunho.itens.some((x,i)=>x.produtoId!==dados.itens[i].produtoId)||!Number.isFinite(d.revisao.total)||d.revisao.total<=0||itens.length!==dados.itens.length||
        itens.some((x,i)=>!Number.isFinite(x.precoUnitario)||x.precoUnitario<=0||x.quantidade!==dados.itens[i].quantidade||modoVenda(x.modalidade)!==String(dados.itens[i].modalidade)))
      return null;
    return itens.map(x=>x.precoUnitario);
  }
  function montarResumoVenda(r,precosConfirmados) {
    const inicio=redefinirCartao(r),d=r.comercial,v=d.rascunho,b=r.balao,rv=d.revisao;
    const dados=r.dadosConferidos,precos=resumoPrecos(d,dados);
    b.append(elemento('h2',precosConfirmados?'Confirmação final da venda':'Conferir preços','simon-sucesso'));
    const lista=elemento('dl',null,'simon-dados');
    campoResumo(lista,'Cliente',v.cliente?.nome);
    campoResumo(lista,'Recebimento',dados.entrega?'Entrega':'Retirada');
    if(dados.entrega)campoResumo(lista,'Endereço',dados.endereco);
    campoResumo(lista,'Pagamento',({1:'Dinheiro recebido',2:'Pix recebido',3:'Fiado',4:'Pix pendente'})[dados.pagamento]);
    if(dados.valorRecebidoConfirmado!=null)campoResumo(lista,'Recebido',moeda(dados.valorRecebidoConfirmado));
    if(dados.vencimento)campoResumo(lista,'Vencimento',dados.vencimento);
    for(const x of rv.itens)campoResumo(lista,(x.quantidade??'—')+' × '+(x.produto||'Produto indefinido')+' · '+(rotulo(modoVenda(x.modalidade)==='1'?'troca':'garrafao_completo')||''),x.precoUnitario!=null?moeda(x.precoUnitario)+' / un. · '+(x.subtotal!=null?moeda(x.subtotal):'A conferir'):'A conferir');
    campoResumo(lista,'Vazios recebidos',dados.vaziosDevolvidos);
    for(const [id,q] of Object.entries(rv.emprestimosEstimados||{}))if(q>0)campoResumo(lista,'Empréstimo '+(r.catalogo.find(x=>String(x.id)===id)?.nome||'garrafão'),q);
    b.append(lista);
    const total=elemento('div',null,'simon-total');total.append(elemento('b','Total'),elemento('strong',rv.total!=null?moeda(rv.total):'A conferir'));b.append(total);
    if(rv.pendencias.length){const ul=elemento('ul',null,'simon-pendencias');for(const p of rv.pendencias)ul.append(elemento('li',p));b.append(ul);}
    const status=elemento('p','','simon-ajuda');status.setAttribute('role','status');b.append(status);
    r.acoes=elemento('div',null,'simon-acoes');
    if(precos&&!precosConfirmados){
      const somentePrecos=rv.pendencias.length>0&&rv.pendencias.every(p=>/^Item \d+: confirme produto, modalidade, quantidade e preço atual\.$/.test(p))&&v.cliente&&v.recebimentoConfirmado===true;
      r.acoes.append(botao(somentePrecos?'Confirmar venda • '+moeda(rv.total):'Confirmar preços','simon-primario',async()=>{
        let registrar=false, novoStatus=status;
        await acaoComercial(r,status,async()=>{
          const atual=await apiAssistente('rascunhos/'+r.id,'PUT',{...dados,versao:r.versao,itens:dados.itens.map((x,i)=>({...x,precoExibidoConfirmado:precos[i]}))});
          validarComercial(r,atual);
          const novos=resumoPrecos(atual,dados);
          const iguais=!!novos&&novos.every((n,i)=>n===precos[i]&&atual.rascunho.itens[i].precoConfirmado===n)&&atual.revisao.total===rv.total;
          registrar=somentePrecos&&iguais&&atual.revisao.revisaoCompleta===true&&atual.revisao.pendencias.length===0&&atual.rascunho.cliente?.id===v.cliente.id&&atual.rascunho.recebimentoConfirmado===true;
          novoStatus=montarResumoVenda(r,iguais);
        });
        // Um único clique explícito autoriza o total que estava na tela.
        // Se qualquer preço/pendência mudar, exige nova conferência.
        if(registrar)await registrarComercial(r,novoStatus,rv.total);
      }));
    }
    if(!precos) b.append(elemento('small','Preços ainda indisponíveis. Edite os dados e revise novamente.'));
    if(precosConfirmados&&rv.revisaoCompleta===true&&rv.pendencias.length===0&&precos&&v.cliente&&v.recebimentoConfirmado===true)
      r.acoes.append(botao('Confirmar venda • '+moeda(rv.total),'simon-primario',()=>registrarComercial(r,status,rv.total)));
    r.acoes.append(botao('Editar dados','simon-secundario',()=>montarVendaComercial(r)),
      botao('Cancelar pedido','simon-secundario',()=>cancelarRevisao(r)));
    b.append(r.acoes);finalizarCartao(r,inicio);return status;
  }
  function chaveConfirmacaoVenda() {
    return 'simon.venda.confirmacao.v1:'+encodeURIComponent(String(sessao?.usuario||'').toLocaleLowerCase('pt-BR'));
  }
  function pendenciaVenda() {
    try { const id=localStorage.getItem(chaveConfirmacaoVenda());return simonId(id)?id:null; }catch{return null;}
  }
  function salvarPendenciaVenda(id) {
    // Só gravamos o identificador opaco — nenhum cliente, preço ou mensagem.
    if(operacaoPendente()||pendenciaDespesa()||pendenciaCompra()||pendenciaEntrega())throw Error('Confira a operação pendente antes de registrar uma venda.');
    const chave=chaveConfirmacaoVenda(),anterior=localStorage.getItem(chave);
    if(anterior&&anterior!==id)throw Error('Já existe uma confirmação pendente. Confira-a antes de registrar outra venda.');
    localStorage.setItem(chave,id);
    if(localStorage.getItem(chave)!==id)throw Error('Não foi possível guardar o identificador de recuperação.');
  }
  function apagarPendenciaVenda(id) {
    try{if(pendenciaVenda()===id)localStorage.removeItem(chaveConfirmacaoVenda());}catch{}
  }
  function comprovanteValido(r,d) {
    return d?.rascunhoId===r.id&&d.idSincronizacao===r.id&&Number.isSafeInteger(d.vendaId)&&d.vendaId>0&&
      d.finalizado===true&&['registrada','ja_registrada'].includes(d.situacao)&&d.venda?.id===d.vendaId;
  }
  function concluirComercial(r,d) {
    if(!comprovanteValido(r,d))throw Error('Confirmação inesperada. Consulte o registro antes de repetir.');
    apagarPendenciaVenda(r.id);desativarRevisao();r.balao.replaceChildren();
    r.balao.append(elemento('h2','✓ Venda registrada','simon-sucesso'),elemento('p','Venda #'+d.vendaId+(Number.isFinite(d.venda.valorTotal)?' · '+moeda(d.venda.valorTotal):'')),
      elemento('small','Registro confirmado pelo servidor. Nenhuma nova venda será enviada ao repetir esta consulta.'));
    figurinha(r.balao);
    if(typeof atualizarLocal==='function')atualizarLocal().catch(()=>{});
    mensagemStatus(''); atualizar();rolar();
  }
  async function registrarComercial(r,status,total) {
    if(!ativo||ocupado||revisao!==r||offline||r.tipo!=='comercial')return;
    try{salvarPendenciaVenda(r.id);}catch(e){status.textContent='Não foi possível garantir a recuperação da venda. '+e.message;return;}
    bloquear(true);
    const versao=r.versao;
    // A partir deste ponto nenhuma saída chama POST novamente automaticamente.
    r.tipo='confirmacao';status.textContent='Registrando venda…';
    try{
      concluirComercial(r,await apiAssistente('vendas/registrar','POST',{rascunhoId:r.id,versao,confirmado:true},45000));
    }catch(e){
      if(e.status===401)return login(e.message);
      if(e.status===400||e.status===422){
        // A API retornou rejeição de validação, não uma falha de transporte.
        // Consulta também a confirmação para não ignorar uma venda preexistente.
        try{
          const recuperada=await apiAssistente('vendas/confirmacoes/'+r.id,'GET');
          concluirComercial(r,recuperada);
        }catch(consulta){
          if(consulta.status===404){
            apagarPendenciaVenda(r.id);r.tipo='comercial';
            montarResumoVenda(r,false);mensagemStatus(e.message+' Revise os dados.');
          }else montarRecuperacaoVenda(r,e.message);
        }
      }else montarRecuperacaoVenda(r,e.message);
    }finally{bloquear(false);}
  }
  function montarRecuperacaoVenda(r,erro) {
    const inicio=redefinirCartao(r),b=r.balao;
    r.tipo='confirmacao'; revisao=r;
    b.append(elemento('h2','Confira a confirmação da venda','simon-sucesso'),
      elemento('p','Não sabemos se a venda foi gravada. Não envie outra venda até conferir o registro.'),
      elemento('small','Identificador: '+r.id));
    const status=elemento('p',erro||'','simon-ajuda');status.setAttribute('role','status');b.append(status);
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao('Consultar confirmação','simon-primario',()=>acaoComercial(r,status,async()=>{
      try{concluirComercial(r,await apiAssistente('vendas/confirmacoes/'+r.id,'GET'));}
      catch(e){if(e.status===404)throw Error('Ainda não localizada. Isso não comprova falha; confira o histórico antes de qualquer novo lançamento.');throw e;}
    })));
    // Apenas libera a tela após conferência humana explícita, sem reenviar.
    r.acoes.append(botao('Já conferi no histórico','simon-secundario',()=>{
      if(ocupado||revisao!==r||!window.confirm('Você conferiu o histórico e resolveu esta venda manualmente? Isso não registra nem cancela nada.'))return;
      apagarPendenciaVenda(r.id);desativarRevisao();b.replaceChildren(elemento('p','Conferência encerrada pelo operador. Nenhum reenvio efetuado.'));atualizar();
    }));
    b.append(r.acoes);finalizarCartao(r,inicio);
  }

  // Quitação integral e devolução de empréstimo: somente dados consultados
  // na API local, sem enviar contas, saldos, IDs ou cadastros ao Gemini.
  const regrasPendencia = {
    quitacao: {rota:'quitacoes',id:'quitacaoId',titulo:'Quitar pagamento',confirmar:'Confirmar quitação',registro:'pagamentoId',objeto:'pagamento'},
    devolucao: {rota:'devolucoes',id:'devolucaoId',titulo:'Devolver garrafão',confirmar:'Confirmar devolução',registro:'registroDevolucaoId',objeto:'devolucao'}
  };
  // Despesas: IA só sugere. O usuário escolhe uma categoria real, confirma
  // o valor e a data; o servidor reaproveita DespesaServico e sua chave única.
  function chaveDespesaPendente(){return chaveConfirmacaoVenda()+':despesa';}
  function pendenciaDespesa(){
    try{const id=localStorage.getItem(chaveDespesaPendente());return simonId(id)?id:null;}catch{return null;}
  }
  function guardarDespesaPendente(id){
    const k=chaveDespesaPendente();
    if(pendenciaVenda()||operacaoPendente()||pendenciaCompra()||pendenciaEntrega()||localStorage.getItem(k))throw Error('Confira a confirmação pendente antes de registrar outra despesa.');
    localStorage.setItem(k,id);
    if(localStorage.getItem(k)!==id)throw Error('Não consegui guardar a confirmação.');
  }
  function apagarDespesaPendente(id){
    try{if(pendenciaDespesa()===id)localStorage.removeItem(chaveDespesaPendente());}catch{}
  }
  function dataDespesaSugerida(data,imagem){
    if(data==='hoje'&&!imagem)return hoje();
    if(data==='ontem'&&!imagem){const d=new Date(hoje()+'T12:00:00Z');d.setUTCDate(d.getUTCDate()-1);return d.toISOString().slice(0,10);}
    if(typeof data==='string'&&/^\d{4}-\d{2}-\d{2}$/.test(data)&&data<=hoje())return data;
    return imagem||data?'':hoje();
  }
  function precosAdministracao(p) {
    return {troca:p.precoTroca,completo:p.precoCompleto,adicional:p.adicionalTransferencia,
      transferencia:Math.round((p.precoTroca+p.adicionalTransferencia)*100)/100};
  }
  function listaPrecosAdmin(b,p) {
    const dl=elemento('dl',null,'simon-dados');
    campoResumo(dl,'Troca',moeda(p.troca));
    campoResumo(dl,'Garrafão completo',p.completo==null?'Negociado':moeda(p.completo));
    campoResumo(dl,'Adicional da transferência',moeda(p.adicional));
    campoResumo(dl,'Transferência (total)',moeda(p.transferencia));
    b.append(dl);
  }
  async function catalogoAdmin(){
    return consultaLista(await api('produtos')).filter(p=>p.ativo===true&&Number.isSafeInteger(p.id)&&p.id>0&&
      typeof p.nome==='string'&&Number.isFinite(p.precoTroca)&&Number.isFinite(p.adicionalTransferencia)&&
      (p.precoCompleto==null||Number.isFinite(p.precoCompleto)));
  }
  async function mostrarAdministracaoContextual(ops){
    if(!Array.isArray(ops)||!ops.length||ops.length>5)throw Error('Sugestões administrativas inválidas.');
    const sugestoes=ops.map(o=>{
      const tipos={cadastrar_cliente:'admin-cliente',editar_cliente:'admin-editar-cliente',reajustar_preco:'admin-preco-lote',consultar_precos:'admin-consulta-precos'};
      if(!o||!Object.hasOwn(tipos,o.acao))throw Error('Operação administrativa inválida.');
      return {...o,tipo:tipos[o.acao],nome:o.cliente,contextual:true};
    });
    if(sugestoes.length===1){await mostrarAdministracao(sugestoes[0]);return;}
    const {balao}=resposta(null,'simon-cartao simon-formulario-pedido');
    balao.append(elemento('h2','Solicitações administrativas','simon-sucesso'),
      elemento('p','Revise uma por vez, na ordem desejada. Nenhuma alteração foi registrada.'));
    const dono=grupo;
    for(const s of sugestoes){
      const titulo={ 'admin-cliente':'Cadastrar cliente','admin-editar-cliente':'Atualizar cliente','admin-preco-lote':'Reajustar preço','admin-consulta-precos':'Consultar preços'}[s.tipo];
      const alvo=s.nome||s.produto||(s.escopo==='todos'?'Todos os produtos':'');
      const b=elemento('button',titulo+(alvo?' · '+alvo:''),'simon-secundario');
      b.type='button';
      b.onclick=async()=>{
        if(!ativo||ocupado||revisao||offline||!b.isConnected)return;
        bloquear(true);
        try{
          await mostrarAdministracao(s);
          linksConversa=linksConversa.filter(x=>x!==b);b.remove();
        }catch(e){mensagemStatus(e.message);}
        finally{bloquear(false);rolar();}
      };
      linksConversa.push(b);dono?.links.push(b);balao.append(b);
    }
    atualizar();
  }
  async function mostrarAdministracao(s){
    if(s.tipo==='admin-consulta-precos'){
      const lista=await catalogoAdmin();
      const {balao}=resposta(null,'simon-cartao simon-formulario-pedido');
      const filtro=lista.filter(p=>!s.produto||simonMarcaNormalizada(p.nome)===simonMarcaNormalizada(s.produto));
      balao.append(elemento('h2','Preços atuais','simon-sucesso'));
      for(const p of filtro){balao.append(elemento('h3',p.nome));listaPrecosAdmin(balao,precosAdministracao(p));}
      if(!filtro.length)balao.append(elemento('p','Nenhum produto correspondente.'));
      finalizarConsulta(balao);return;
    }
    const r={tipo:'admin-edicao',operacao:s.tipo==='admin-cliente'?'clientes':s.tipo==='admin-editar-cliente'?'clientes-edicao':'precos',sugestao:s};
    // Se o catálogo falhar, nenhuma revisão fica bloqueada.
    if(s.tipo==='admin-preco-lote')r.operacao='precos-lote';
    if(r.operacao.startsWith('precos'))r.produtos=await catalogoAdmin();
    if(r.operacao==='clientes-edicao')r.clientes=consultaLista(await api('clientes')).filter(c=>c.ativo===true&&Number.isSafeInteger(c.id)&&c.id>0&&typeof c.nome==='string');
    r.balao=resposta(null,'simon-cartao simon-formulario-pedido').balao;
    revisao=r;
    const editor=montarEdicaoAdmin(r);
    // A interpretação pode antecipar a conferência, nunca a confirmação.
    // Somente quando todos os dados obrigatórios e o alvo estiverem definidos.
    if(!s.contextual||!ativo||offline||revisao!==r)return;
    let dto;
    try{dto=editor.ler();}catch{return;}
    if(r.operacao==='clientes'&&dto.nome.length<2)return;
    if(r.operacao==='clientes-edicao'){
      const candidatos=r.clientes.filter(c=>s.nome&&simonNormalizarConsulta(c.nome)===simonNormalizarConsulta(s.nome));
      if(candidatos.length!==1||dto.nome.length<2||
        ![s.nomeNovo,s.telefone,s.endereco,s.pontoReferencia].some(v=>typeof v==='string'&&v.trim()))return;
    }
    if(r.operacao==='precos-lote'&&(!['todos','produto'].includes(s.escopo)||s.escopo!==dto.escopo))return;
    editor.status.textContent='Conferindo no Simon Águas…';
    try{await editor.revisar(dto);}
    catch(e){
      if(e.status===401)return login(e.message);
      editor.status.textContent=e.message;
    }
  }
  function montarEdicaoAdmin(r,dados=null,erro=''){
    const inicio=redefinirCartao(r),b=r.balao,p=r.sugestao;
    r.tipo='admin-edicao';r.token=null;r.incerto=false;
    b.append(elemento('h2',r.operacao==='clientes'?'Cadastrar cliente':r.operacao==='clientes-edicao'?'Atualizar cliente':'Ajustar preço','simon-sucesso'),
      elemento('p','Confira os campos. Nenhuma alteração foi registrada.','simon-ajuda'));
    const campos=elemento('div',null,'simon-campos-pedido');
    let ler;
    if(!r.operacao.startsWith('precos')){
      let seletor=null, inicial=dados??(r.operacao==='clientes'?p:null);
      if(r.operacao==='clientes-edicao'){
        const encontrados=r.clientes.filter(c=>p.nome&&simonNormalizarConsulta(c.nome)===simonNormalizarConsulta(p.nome));
        seletor=campoPendencia(campos,'Cliente a atualizar',dados?.clienteId??(encontrados.length===1?encontrados[0].id:''),{inteiro:true,
          opcoes:[['','Selecionar…'],...r.clientes.map(c=>[c.id,c.nome+' · #'+c.id])]});
        const escolhido=r.clientes.find(c=>String(c.id)===seletor.value);
        inicial=dados??(escolhido?{...escolhido,...(encontrados.length===1?{
          nome:p.nomeNovo??escolhido.nome,telefone:p.telefone??escolhido.telefone,
          endereco:p.endereco??escolhido.endereco,pontoReferencia:p.pontoReferencia??escolhido.pontoReferencia
        }: {})}:null);
        if(p.nomeNovo||p.telefone||p.endereco||p.pontoReferencia)
          b.append(elemento('small','Sugestões da mensagem: '+[p.nomeNovo,p.telefone,p.endereco,p.pontoReferencia].filter(Boolean).join(' · ')+'. Confira o cliente e os campos.'));
      }
      const nome=campoPendencia(campos,'Nome do cliente',inicial?.nome??(seletor?'':p.nome??''),{inteiro:true,maxLength:100});
      const telefone=campoPendencia(campos,'Telefone com DDD (opcional)',inicial?.telefone??'',{inteiro:true,maxLength:40,tipo:'tel'});
      const endereco=campoPendencia(campos,'Endereço (opcional)',inicial?.endereco??'',{inteiro:true,maxLength:250});
      const referencia=campoPendencia(campos,'Ponto de referência (opcional)',inicial?.pontoReferencia??'',{inteiro:true,maxLength:250});
      if(seletor)seletor.onchange=()=>{
        const c=r.clientes.find(x=>String(x.id)===seletor.value);
        nome.value=c?.nome??'';telefone.value=c?.telefone??'';endereco.value=c?.endereco??'';referencia.value=c?.pontoReferencia??'';
      };
      ler=()=>{
        const dto={nome:nome.value.trim(),telefone:telefone.value.trim()||null,endereco:endereco.value.trim()||null,pontoReferencia:referencia.value.trim()||null};
        if(seletor){
          if(!r.clientes.some(c=>String(c.id)===seletor.value))throw Error('Selecione um cadastro ativo.');
          dto.clienteId=Number(seletor.value);
        }
        return dto;
      };
    }else if(r.operacao==='precos-lote'){
      const candidatos=r.produtos.filter(x=>p.produto&&simonMarcaNormalizada(x.nome)===simonMarcaNormalizada(p.produto));
      const prod=campoPendencia(campos,'Escopo',dados?(dados.produtoId??'todos'):(p.escopo==='todos'?'todos':candidatos.length===1?candidatos[0].id:''),{inteiro:true,opcoes:[['','Selecionar…'],['todos','Todos os produtos ativos'],...r.produtos.map(x=>[x.id,x.nome])]});
      const modal=campoPendencia(campos,'Modalidade',dados?.modalidade??p.modalidade??'',{inteiro:true,opcoes:[['','Selecionar…'],['troca','Troca'],['completo','Garrafão completo'],['adicional','Adicional da transferência']]});
      const modo=campoPendencia(campos,'Operação',dados?.modo??p.modo??'',{inteiro:true,opcoes:[['','Selecionar…'],['fixar','Definir preço final (R$)'],['somar','Somar ou reduzir (R$)'],['percentual','Reajustar (%)']]});
      const valor=campoPendencia(campos,'Valor do reajuste',dados?.valor??p.valor??'',{inteiro:true,tipo:'number',step:'.01'});
      campos.append(elemento('small','Use valor negativo para reduzir por diferença ou percentual. Confira todos os produtos na próxima etapa.'));
      ler=()=>{
        const v=Number(valor.value.replace(',','.'));
        if((prod.value!=='todos'&&!r.produtos.some(x=>String(x.id)===prod.value))||!['troca','completo','adicional'].includes(modal.value)||
          !['fixar','somar','percentual'].includes(modo.value)||!/^-[0-9]+(?:[.,][0-9]{1,2})?$|^[0-9]+(?:[.,][0-9]{1,2})?$/.test(valor.value)||
          !Number.isFinite(v)||v===0||Math.abs(v)>9999999999.99||(modo.value==='fixar'&&v<0))throw Error('Confira escopo, modalidade, operação e valor.');
        return {escopo:prod.value==='todos'?'todos':'produto',produtoId:prod.value==='todos'?null:Number(prod.value),modalidade:modal.value,modo:modo.value,valor:v};
      };
    }else{
      const candidatos=r.produtos.filter(x=>p.produto&&simonMarcaNormalizada(x.nome)===simonMarcaNormalizada(p.produto));
      const prod=campoPendencia(campos,'Produto',dados?.produtoId??(candidatos.length===1?candidatos[0].id:''),{inteiro:true,opcoes:[['','Selecionar…'],...r.produtos.map(x=>[x.id,x.nome])]});
      const modal=campoPendencia(campos,'Modalidade',dados?.modalidade??p.modalidade??'',{inteiro:true,opcoes:[['','Selecionar…'],['troca','Troca'],['completo','Garrafão completo'],['adicional','Adicional da transferência']]});
      const valor=campoPendencia(campos,'Novo valor (R$)',dados?.valor??p.valor??'',{inteiro:true,tipo:'number',min:.01,max:9999999999.99,step:'.01'});
      const atuais=elemento('div');
      const mostrar=()=>{atuais.replaceChildren();const sel=r.produtos.find(x=>String(x.id)===prod.value);if(sel)listaPrecosAdmin(atuais,precosAdministracao(sel));};
      prod.onchange=mostrar;mostrar();campos.append(atuais);
      ler=()=>{
        if(!r.produtos.some(x=>String(x.id)===prod.value)||!['troca','completo','adicional'].includes(modal.value)||
          !/^\d+(?:[.,]\d{1,2})?$/.test(valor.value)||Number(valor.value.replace(',','.'))<=0||
          Number(valor.value.replace(',','.'))>9999999999.99)throw Error('Selecione produto, modalidade e valor positivo com até duas casas decimais.');
        return {produtoId:Number(prod.value),modalidade:modal.value,valor:Number(valor.value.replace(',','.'))};
      };
    }
    b.append(campos);
    const status=statusPendencia(b);status.textContent=erro;
    r.acoes=elemento('div',null,'simon-acoes');
    const revisar=async(dto=ler())=>{
      const d=await apiAssistente('administracao/'+r.operacao+'/revisar','POST',dto);
      if(!ativo||revisao!==r)return;
      if(d?.somenteRevisao!==true)throw Error('Revisão administrativa inválida.');
      montarRevisaoAdmin(r,d,dto);
    };
    r.acoes.append(botao(r.operacao.startsWith('precos')?'Revisar reajuste':'Conferir cadastro','simon-primario',
      ()=>acaoComercial(r,status,()=>revisar())),botao('Cancelar','simon-secundario',()=>cancelarRevisao(r)));
    b.append(r.acoes);finalizarCartao(r,inicio);
    return {ler,revisar,status};
  }
  function montarRevisaoAdmin(r,d,dto){
    if(!r.operacao.startsWith('precos')){
      if(!d.dados||!Array.isArray(d.pendencias)||!Array.isArray(d.avisos)||
        (r.operacao==='clientes-edicao'&&(d.clienteId!==dto.clienteId||!d.antes)))throw Error('Cadastro não pôde ser revisado.');
    }else if(r.operacao==='precos-lote'){
      if(!Array.isArray(d.itens)||!d.itens.length||d.itens.length>50||d.itens.some(i=>!i.antes||!i.depois||!Number.isSafeInteger(i.produtoId)||typeof i.produto!=='string')||
        (dto.produtoId!==null&&(d.itens.length!==1||d.itens[0].produtoId!==dto.produtoId)))throw Error('Lote inválido.');
      r.itens=d.itens;
    }else if(d.produtoId!==dto.produtoId||!d.antes||!d.depois)throw Error('Preço não pôde ser revisado.');
    const inicio=redefinirCartao(r),b=r.balao;
    r.tipo='admin-revisao';r.token=typeof d.revisao==='string'&&d.revisao?d.revisao:null;r.dto=dto;
    if(!r.operacao.startsWith('precos')){
      const c=d.dados, edicao=r.operacao==='clientes-edicao';
      b.append(elemento('h2',edicao?'Confirmar atualização · Cliente #'+d.clienteId:'Confirmar novo cliente','simon-sucesso'));
      const listar=(v)=>{
        const dl=elemento('dl',null,'simon-dados');
        campoResumo(dl,'Nome',v.nome);campoResumo(dl,'Telefone',v.telefone);
        campoResumo(dl,'Endereço',v.endereco);campoResumo(dl,'Referência',v.pontoReferencia);b.append(dl);
      };
      if(edicao){b.append(elemento('h3','Dados atuais'));listar(d.antes);b.append(elemento('h3','Após a confirmação'));}
      listar(c);
      for(const msg of [...d.pendencias,...d.avisos])b.append(elemento('p',msg,'simon-ajuda'));
      for(const c of d.busca?.candidatos||[])b.append(elemento('small',c.nome+' · '+(c.telefoneMascarado||'Sem telefone')+(c.ativo?'':' · Inativo')));
      if(d.revisaoCompleta!==true||d.pendencias.length)r.token=null;
    }else if(r.operacao==='precos-lote'){
      b.append(elemento('h2','Confirmar reajuste · '+d.itens.length+' produto(s)','simon-sucesso'));
      for(const i of d.itens){
        b.append(elemento('h3',i.produto),elemento('small','Valores atuais'));listaPrecosAdmin(b,i.antes);
        b.append(elemento('small','Após a confirmação'));listaPrecosAdmin(b,i.depois);
      }
      b.append(elemento('small','Todos os valores serão alterados juntos. Vendas registradas permanecem intactas.'));
    }else{
      b.append(elemento('h2','Confirmar reajuste · '+d.produto,'simon-sucesso'),
        elemento('h3','Valores atuais'));
      listaPrecosAdmin(b,d.antes);b.append(elemento('h3','Após a confirmação'));
      listaPrecosAdmin(b,d.depois);
      b.append(elemento('small','O preço será usado nas novas vendas. Vendas já registradas não serão alteradas. Pedidos offline com preço antigo podem exigir revisão.'));
    }
    b.append(elemento('p','Nenhuma alteração foi registrada.','simon-ajuda'));
    const status=statusPendencia(b); r.acoes=elemento('div',null,'simon-acoes');
    if(r.token)r.acoes.append(botao(r.operacao==='clientes'?'Confirmar cadastro':r.operacao==='clientes-edicao'?'Confirmar atualização':'Confirmar reajuste',
      'simon-primario',()=>confirmarAdmin(r,status)));
    r.acoes.append(botao('Editar dados','simon-secundario',()=>{if(!ocupado&&revisao===r)montarEdicaoAdmin(r,dto);}),
      botao('Cancelar','simon-secundario',()=>cancelarRevisao(r)));
    b.append(r.acoes);finalizarCartao(r,inicio);
  }
  async function confirmarAdmin(r,status){
    if(!ativo||ocupado||revisao!==r||offline||!r.token)return;
    bloquear(true);r.tipo='confirmacao-admin';
    try{
      const d=await apiAssistente('administracao/'+r.operacao+'/confirmar','POST',{revisao:r.token,confirmado:true},45000);
      if(d?.finalizado!==true||(r.operacao==='clientes'?
        !['cadastrado','ja_cadastrado'].includes(d.situacao)||!Number.isSafeInteger(d.cliente?.id):r.operacao==='clientes-edicao'?
        !['atualizado','ja_corresponde'].includes(d.situacao)||d.cliente?.id!==r.dto.clienteId:
        r.operacao==='precos-lote'?
        !['atualizado','ja_corresponde'].includes(d.situacao)||!Array.isArray(d.itens)||
          JSON.stringify(d.itens)!==JSON.stringify(r.itens):
        !['atualizado','ja_corresponde'].includes(d.situacao)||d.produtoId!==r.dto.produtoId||!d.precos))
        throw Error('Resposta de confirmação inesperada.');
      desativarRevisao();r.token=null;r.balao.replaceChildren();
      if(r.operacao==='clientes'){
        r.balao.append(elemento('h2',d.situacao==='cadastrado'?'✓ Cliente cadastrado':'✓ Cliente já cadastrado','simon-sucesso'),
          elemento('p',d.cliente.nome+' · #'+d.cliente.id));
      }else if(r.operacao==='clientes-edicao'){
        r.balao.append(elemento('h2',d.situacao==='atualizado'?'✓ Cliente atualizado':'✓ Cadastro já corresponde à revisão','simon-sucesso'),
          elemento('p',d.cliente.nome+' · #'+d.cliente.id));
      }else if(r.operacao==='precos-lote'){
        r.balao.append(elemento('h2',d.situacao==='atualizado'?'✓ Reajuste confirmado':'✓ Preços já correspondem','simon-sucesso'));
        for(const i of d.itens){r.balao.append(elemento('h3',i.produto));listaPrecosAdmin(r.balao,i.depois);}
      }else{
        r.balao.append(elemento('h2',d.situacao==='atualizado'?'✓ Preço atualizado':'✓ Preço já corresponde à revisão','simon-sucesso'),elemento('p',d.produto));
        listaPrecosAdmin(r.balao,d.precos);
      }
      figurinha(r.balao);
      try{await atualizarLocal();}catch{r.balao.append(elemento('small','Registro confirmado. Os dados offline serão atualizados na próxima sincronização.'));}
    }catch(e){
      if(e.status===401)return login(e.message);
      if((e.status===400||e.status===409)&&!r.incerto){
        montarEdicaoAdmin(r,r.dto,e.message);return;
      }
      // Sem resposta confirmada, não criar outro cadastro ou outro reajuste.
      // O mesmo token pode ser consultado por reenvio idempotente enquanto válido.
      r.incerto=true;
      const inicio=redefinirCartao(r),b=r.balao;
      b.append(elemento('h2','Confira a confirmação','simon-sucesso'),elemento('p','Não recebemos uma confirmação conclusiva. Não prepare outra alteração antes de conferir o registro.'));
      const msg=statusPendencia(b);msg.textContent=e.message;
      r.acoes=elemento('div',null,'simon-acoes');
      r.acoes.append(botao('Tentar a mesma confirmação','simon-primario',()=>confirmarAdmin(r,msg)),
        botao('Já conferi no sistema','simon-secundario',()=>{
          if(ocupado||revisao!==r||!window.confirm('Confirme que verificou o cadastro ou os preços antes de encerrar.'))return;
          desativarRevisao();r.token=null;b.replaceChildren(elemento('p','Conferência encerrada sem novo envio.'));atualizar();
        }));
      b.append(r.acoes);finalizarCartao(r,inicio);
    }finally{bloquear(false);if(ativo)rolar();}
  }

  async function mostrarDespesa(sugestao,texto,imagem){
    const {balao}=resposta(null,'simon-cartao simon-formulario-pedido');
    const r={tipo:'despesa',balao,sugestao,texto,imagem};
    revisao=r;
    await carregarCategoriasDespesa(r);
  }
  async function carregarCategoriasDespesa(r){
    try{
      const lista=await api('despesas/categorias');
      if(!Array.isArray(lista))throw Error('Categorias indisponíveis.');
      r.categorias=lista.filter(c=>c?.ativo===true&&Number.isSafeInteger(c.id)&&c.id>0&&typeof c.nome==='string'&&simonNormalizarConsulta(c.nome)!=='compra de agua');
      montarFormDespesa(r);
    }catch(e){
      if(e.status===401) return login(e.message);
      const inicio=redefinirCartao(r),b=r.balao;
      b.append(elemento('h2','Conferir despesa','simon-sucesso'),elemento('p','Não consegui carregar as categorias.'));
      const status=statusPendencia(b);status.textContent=e.message;
      r.acoes=elemento('div',null,'simon-acoes');
      r.acoes.append(botao('Tentar carregar categorias','simon-primario',()=>acaoComercial(r,status,()=>carregarCategoriasDespesa(r))),
        botao('Cancelar despesa','simon-secundario',()=>cancelarRevisao(r)));
      b.append(r.acoes);finalizarCartao(r,inicio);
    }
  }
  function montarFormDespesa(r,dados=null,erro=''){
    const inicio=redefinirCartao(r),b=r.balao,p=r.sugestao;
    r.tipo='despesa';
    b.append(elemento('h2','Conferir despesa','simon-sucesso'),elemento('p','Revise os dados. Nenhuma despesa foi registrada.','simon-ajuda'));
    const campos=elemento('div',null,'simon-campos-pedido');
    const sugerida=simonCategoriaDespesa(r.categorias,p.categoria,p.descricao);
    const categoria=campoPendencia(campos,'Categoria',dados?.categoriaDespesaId??(sugerida??''),{inteiro:true,opcoes:[['','Selecionar…'],...r.categorias.map(c=>[c.id,c.nome])]});
    const descricao=campoPendencia(campos,'Descrição (opcional)',dados?.descricao??(typeof p.descricao==='string'?p.descricao:''),{inteiro:true,maxLength:200});
    const valor=campoPendencia(campos,'Valor (R$)',dados?.valor??(Number.isFinite(p.valor)?p.valor:''),{tipo:'number',min:.01,max:9999999999.99,step:'.01'});
    const data=campoPendencia(campos,'Data',dados?.data??dataDespesaSugerida(p.data,r.imagem),{tipo:'date',max:hoje()});
    b.append(campos,elemento('small','Compras de água são registradas em Estoque e compras, não aqui.'));
    if(!r.categorias.length)b.append(elemento('small','Nenhuma categoria de despesa comum ativa.'));
    const status=statusPendencia(b);status.textContent=erro;
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao('Registrar despesa','simon-primario',async()=>{
      if(!ativo||ocupado||revisao!==r||offline)return;
      const c=r.categorias.find(x=>String(x.id)===categoria.value),v=Number(valor.value),dia=data.value,desc=descricao.value.trim();
      const validoData=/^\d{4}-\d{2}-\d{2}$/.test(dia)&&dia<=hoje()&&Number.isFinite(Date.parse(dia+'T12:00:00Z'))&&new Date(dia+'T12:00:00Z').toISOString().slice(0,10)===dia;
      if(!c||!/^\d+(?:\.\d{1,2})?$/.test(valor.value)||!Number.isFinite(v)||v<=0||v>9999999999.99||!validoData||desc.length>200){
        status.textContent='Confira categoria, valor positivo com até duas casas decimais e data não futura.';return;
      }
      if(!window.confirm('Registrar despesa de '+moeda(v)+' em '+c.nome+' na data '+dia+'?'+(desc?'\n'+desc:'')))return;
      let id;
      try{id=crypto.randomUUID();guardarDespesaPendente(id);}
      catch(e){status.textContent=e.message;return;}
      r.id=id;
      const dto={idSincronizacao:id,confirmado:true,categoriaDespesaId:c.id,descricao:desc||null,valor:v,data:dia};
      bloquear(true);r.tipo='confirmacao-despesa';
      try{concluirDespesa(r,await apiAssistente('despesas/registrar','POST',dto,45000));}
      catch(e){
        if(e.status===401)return login(e.message);
        if(e.status===400){apagarDespesaPendente(id);r.id=null;montarFormDespesa(r,dto,e.message);}
        else montarRecuperacaoDespesa(r,e.message);
      }finally{bloquear(false);}
    }),botao('Cancelar despesa','simon-secundario',()=>cancelarRevisao(r)));
    b.append(r.acoes);finalizarCartao(r,inicio);
  }
  function concluirDespesa(r,d){
    if(d?.idSincronizacao!==r.id||d.finalizado!==true||!['registrada','ja_registrada'].includes(d.situacao)||
      !Number.isSafeInteger(d.despesaId)||d.despesaId<=0||d.despesa?.id!==d.despesaId||d.despesa.idSincronizacao!==r.id||
      !Number.isFinite(d.despesa.valor)||d.despesa.valor<=0)
      throw Error('Confirmação inesperada. Consulte o registro antes de repetir.');
    apagarDespesaPendente(r.id);desativarRevisao();r.balao.replaceChildren();
    r.balao.append(elemento('h2','✓ Despesa registrada','simon-sucesso'),
      elemento('p','Despesa #'+d.despesaId+' · '+moeda(d.despesa.valor)),
      elemento('small',d.despesa.nomeCategoria||'Registro confirmado pelo servidor.'));
    figurinha(r.balao);mensagemStatus();atualizar();rolar();
  }
  function montarRecuperacaoDespesa(r,erro){
    const inicio=redefinirCartao(r),b=r.balao;
    r.tipo='confirmacao-despesa';revisao=r;
    b.append(elemento('h2','Confira o registro da despesa','simon-sucesso'),
      elemento('p','Não reenvie a despesa. Consulte a confirmação ou confira o histórico.'),
      elemento('small','Identificador: '+r.id));
    const status=statusPendencia(b);status.textContent=erro||'';
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao('Consultar confirmação','simon-primario',()=>acaoComercial(r,status,async()=>{
      try{concluirDespesa(r,await apiAssistente('despesas/confirmacoes/'+r.id,'GET'));}
      catch(e){if(e.status===404)throw Error('Ainda não localizada. Isso não comprova falha. Confira o histórico antes de repetir.');throw e;}
    })),botao('Já conferi no histórico','simon-secundario',()=>{
      if(ocupado||revisao!==r||!window.confirm('Conferiu e resolveu a despesa manualmente? Nenhum registro será enviado.'))return;
      apagarDespesaPendente(r.id);desativarRevisao();b.replaceChildren(elemento('p','Conferência encerrada. Nenhum reenvio efetuado.'));atualizar();
    }));
    b.append(r.acoes);finalizarCartao(r,inicio);
  }

  function chaveCompraPendente(){return chaveConfirmacaoVenda()+':compra';}
  function pendenciaCompra(){
    try{const id=localStorage.getItem(chaveCompraPendente());return simonId(id)?id:null;}catch{return null;}
  }
  function guardarCompraPendente(id){
    const k=chaveCompraPendente();
    if(pendenciaVenda()||operacaoPendente()||pendenciaDespesa()||pendenciaEntrega()||localStorage.getItem(k))throw Error('Confira a confirmação pendente antes de registrar outra compra.');
    localStorage.setItem(k,id);
    if(localStorage.getItem(k)!==id)throw Error('Não consegui guardar a confirmação.');
  }
  function apagarCompraPendente(id){
    try{if(pendenciaCompra()===id)localStorage.removeItem(chaveCompraPendente());}catch{}
  }
  async function mostrarCompra(sugestao,imagem){
    const {balao}=resposta(null,'simon-cartao simon-formulario-pedido');
    const r={tipo:'compra',balao,sugestao,imagem};revisao=r;
    await carregarProdutosCompra(r);
  }
  async function carregarProdutosCompra(r){
    try{
      const lista=await api('produtos');
      if(!Array.isArray(lista))throw Error('Catálogo indisponível.');
      r.catalogoCompra=lista.filter(p=>p?.ativo===true&&Number.isSafeInteger(p.id)&&p.id>0&&typeof p.nome==='string');
      r.produtos=r.catalogoCompra.filter(p=>p.controlaEstoque===true);
      montarFormCompra(r);
    }catch(e){
      if(e.status===401)return login(e.message);
      const inicio=redefinirCartao(r),b=r.balao;
      b.append(elemento('h2','Conferir compra','simon-sucesso'),elemento('p','Não consegui carregar o catálogo.'));
      const status=statusPendencia(b);status.textContent=e.message;
      r.acoes=elemento('div',null,'simon-acoes');
      r.acoes.append(botao('Tentar carregar produtos','simon-primario',()=>acaoComercial(r,status,()=>carregarProdutosCompra(r))),botao('Cancelar compra','simon-secundario',()=>cancelarRevisao(r)));
      b.append(r.acoes);finalizarCartao(r,inicio);
    }
  }
  function montarFormCompra(r,dados=null,erro=''){
    const inicio=redefinirCartao(r),b=r.balao,p=r.sugestao;r.tipo='compra';
    b.append(elemento('h2','Conferir compra de água','simon-sucesso'),elemento('p','Revise a entrada de estoque. Nenhuma compra foi registrada.','simon-ajuda'));
    const campos=elemento('div',null,'simon-campos-pedido');
    const marca=simonMarcaNormalizada(p.produto);
    const iguais=marca?r.catalogoCompra.filter(x=>simonMarcaNormalizada(x.nome)===marca):[];
    const unica=iguais.length===1&&iguais[0].controlaEstoque===true?iguais[0]:null;
    const produto=campoPendencia(campos,'Marca',dados?.produtoId??(unica?.id??''),{inteiro:true,opcoes:[['','Selecionar…'],...r.produtos.map(x=>[x.id,x.nome])]});
    if(p.produto&&!unica){
      const semEstoque=iguais.length===1&&iguais[0].controlaEstoque!==true;
      campos.append(elemento('small',semEstoque?'A marca '+p.produto+' não tem controle de estoque. Não registre esta compra em outra marca. Confira o cadastro.':iguais.length>1?'Há mais de uma marca correspondente. Escolha a correta.':'Marca mencionada: '+p.produto+'. Selecione no catálogo.'));
    }
    const qtd=campoPendencia(campos,'Quantidade',dados?.quantidade??(Number.isSafeInteger(p.quantidade)&&p.quantidade>0&&p.quantidade<=2147483647?p.quantidade:''),{tipo:'number',min:1,max:2147483647,step:'1'});
    const custo=campoPendencia(campos,'Custo por unidade (R$)',dados?.custoUnitario??(Number.isFinite(p.custoUnitario)&&p.custoUnitario>0?p.custoUnitario:''),{tipo:'number',min:.01,max:9999999999.99,step:'.01'});
    const data=campoPendencia(campos,'Data da compra',dados?.data??dataDespesaSugerida(p.data,r.imagem),{tipo:'date',max:hoje()});
    const total=elemento('div',null,'simon-total'),valorTotal=elemento('strong','A conferir');
    total.append(elemento('b','Total da compra'),valorTotal);
    function valorCompra(){
      const q=Number(qtd.value),c=Number(custo.value),centavos=q*Math.round(c*100);
      return /^\d+$/.test(qtd.value)&&Number.isInteger(q)&&q>0&&q<=2147483647&&/^\d+(?:\.\d{1,2})?$/.test(custo.value)&&
        c>0&&Number.isSafeInteger(centavos)&&centavos<=999999999999?centavos/100:null;
    }
    qtd.oninput=custo.oninput=()=>{const v=valorCompra();valorTotal.textContent=v===null?'A conferir':moeda(v);};qtd.oninput();
    b.append(campos,total,elemento('small','A compra acrescenta unidades ao estoque e gera uma única despesa automaticamente. Não lance a mesma compra novamente em Despesas.'));
    if(!r.produtos.length)b.append(elemento('small','Nenhum produto ativo com controle de estoque.'));
    const status=statusPendencia(b);status.textContent=erro;
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao('Registrar compra','simon-primario',async()=>{
      if(!ativo||ocupado||revisao!==r||offline)return;
      const p=r.produtos.find(x=>String(x.id)===produto.value),v=valorCompra(),dia=data.value;
      const validoData=/^\d{4}-\d{2}-\d{2}$/.test(dia)&&dia<=hoje()&&Number.isFinite(Date.parse(dia+'T12:00:00Z'))&&new Date(dia+'T12:00:00Z').toISOString().slice(0,10)===dia;
      if(!p||v===null||!validoData){status.textContent='Confira marca, quantidade positiva, custo por unidade e data não futura.';return;}
      if(!window.confirm('Registrar compra de '+qtd.value+' × '+p.nome+' por '+moeda(v)+' em '+dia+'? Será gerada uma despesa de igual valor.'))return;
      let id;try{id=crypto.randomUUID();guardarCompraPendente(id);}catch(e){status.textContent=e.message;return;}
      r.id=id;
      const dto={idSincronizacao:id,confirmado:true,produtoId:p.id,quantidade:Number(qtd.value),custoUnitario:Number(custo.value),data:dia};
      bloquear(true);r.tipo='confirmacao-compra';
      try{concluirCompra(r,await apiAssistente('compras/registrar','POST',dto,45000));}
      catch(e){
        if(e.status===401)return login(e.message);
        // Uma rejeição HTTP permite editar somente após verificar que não há comprovante.
        if(e.status===400){
          try{concluirCompra(r,await apiAssistente('compras/confirmacoes/'+id,'GET'));}
          catch(c){if(c.status===404){apagarCompraPendente(id);r.id=null;montarFormCompra(r,dto,e.message);}else montarRecuperacaoCompra(r,e.message);}
        }else montarRecuperacaoCompra(r,e.message);
      }finally{bloquear(false);}
    }),botao('Cancelar compra','simon-secundario',()=>cancelarRevisao(r)));
    b.append(r.acoes);finalizarCartao(r,inicio);
  }
  function concluirCompra(r,d){
    if(d?.idSincronizacao!==r.id||d.finalizado!==true||!['registrada','ja_registrada'].includes(d.situacao)||
      !Number.isSafeInteger(d.compraId)||d.compraId<=0||!Number.isSafeInteger(d.despesaId)||d.despesaId<=0||
      d.compra?.id!==d.compraId||d.compra.idSincronizacao!==r.id||d.compra.tipo!=='Entrada'||d.compra.despesaId!==d.despesaId||
      !Number.isFinite(d.compra.custoTotal)||d.compra.custoTotal<=0)
      throw Error('Confirmação inesperada. Consulte o registro antes de repetir.');
    apagarCompraPendente(r.id);desativarRevisao();r.balao.replaceChildren();
    r.balao.append(elemento('h2','✓ Compra registrada','simon-sucesso'),
      elemento('p','Compra #'+d.compraId+' · '+moeda(d.compra.custoTotal)),
      elemento('small',d.compra.quantidade+' × '+d.compra.nomeProduto+' · Despesa #'+d.despesaId+' vinculada'));
    figurinha(r.balao);mensagemStatus();atualizar();rolar();
  }
  function montarRecuperacaoCompra(r,erro){
    const inicio=redefinirCartao(r),b=r.balao;
    r.tipo='confirmacao-compra';revisao=r;
    b.append(elemento('h2','Confira o registro da compra','simon-sucesso'),
      elemento('p','Não reenvie a compra. Consulte a confirmação ou confira o histórico.'),
      elemento('small','Identificador: '+r.id));
    const status=statusPendencia(b);status.textContent=erro||'';
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao('Consultar confirmação','simon-primario',()=>acaoComercial(r,status,async()=>{
      try{concluirCompra(r,await apiAssistente('compras/confirmacoes/'+r.id,'GET'));}
      catch(e){if(e.status===404)throw Error('Ainda não localizada. Isso não comprova falha. Confira o histórico antes de repetir.');throw e;}
    })),botao('Já conferi no histórico','simon-secundario',()=>{
      if(ocupado||revisao!==r||!window.confirm('Conferiu e resolveu a compra manualmente? Nenhum registro será enviado.'))return;
      apagarCompraPendente(r.id);desativarRevisao();b.replaceChildren(elemento('p','Conferência encerrada. Nenhum reenvio efetuado.'));atualizar();
    }));
    b.append(r.acoes);finalizarCartao(r,inicio);
  }

  function chaveEntregaPendente(){return chaveConfirmacaoVenda()+':entrega';}
  function pendenciaEntrega(){
    try{const n=Number(localStorage.getItem(chaveEntregaPendente()));return Number.isSafeInteger(n)&&n>0?n:null;}catch{return null;}
  }
  function guardarEntregaPendente(id){
    if(pendenciaVenda()||operacaoPendente()||pendenciaDespesa()||pendenciaCompra()||pendenciaEntrega())throw Error('Confira a confirmação pendente antes de continuar.');
    const k=chaveEntregaPendente();localStorage.setItem(k,String(id));
    if(localStorage.getItem(k)!==String(id))throw Error('Não consegui guardar a confirmação.');
  }
  function apagarEntregaPendente(id){
    if(pendenciaEntrega()===id)localStorage.removeItem(chaveEntregaPendente());
  }
  function entregaValida(v){
    return v&&Number.isSafeInteger(v.id)&&v.id>0&&Number.isSafeInteger(v.clienteId)&&v.clienteId>0&&typeof v.nomeCliente==='string'&&v.entrega===true&&v.entregaAcompanhada===true&&
      Number.isFinite(Date.parse(v.dataVenda))&&Number.isFinite(v.valorTotal)&&v.valorTotal>0&&Number.isFinite(v.saldoPendente)&&v.saldoPendente>=0&&
      Array.isArray(v.itens)&&v.itens.length>0&&v.itens.every(i=>typeof i.nomeProduto==='string'&&Number.isSafeInteger(i.quantidade)&&i.quantidade>0);
  }
  async function mostrarEntrega(sugestao){
    const {balao}=resposta(null,'simon-cartao simon-formulario-pedido');
    const r={tipo:'entrega',balao,sugestao,termo:sugestao.cliente||''};revisao=r;
    await carregarEntregasSimon(r);
  }
  async function carregarEntregasSimon(r){
    try{
      const lista=consultaLista(await api('entregas'));
      r.entregas=lista.map(e=>e.venda).filter(v=>entregaValida(v)&&!v.dataEntrega);
      montarListaEntregasSimon(r);
    }catch(e){
      if(e.status===401||e.status===403)return login(e.message);
      r.entregas=[];montarListaEntregasSimon(r,e.message);
    }
  }
  function montarListaEntregasSimon(r,erro=''){
    const inicio=redefinirCartao(r),b=r.balao;
    b.append(elemento('h2','Selecionar entrega pendente','simon-sucesso'),elemento('small','Escolha a venda que realmente foi entregue. Nenhuma alteração foi registrada.'));
    const campos=elemento('div',null,'simon-campos-pedido');
    const busca=campoPendencia(campos,'Buscar cliente',r.termo,{inteiro:true,maxLength:100});
    b.append(campos);
    const lista=elemento('div'),status=statusPendencia(b);status.textContent=erro;
    const render=()=>{
      // Controles antigos não podem ser ativados após a busca.
      for(const x of r.botoesLista||[]){x.disabled=true;controles=controles.filter(c=>c!==x);}
      r.botoesLista=[];lista.replaceChildren();
      const termo=simonNormalizarConsulta(busca.value);
      const encontrados=r.entregas.filter(v=>!termo||simonNormalizarConsulta(v.nomeCliente).includes(termo));
      for(const v of encontrados){
        const linha=elemento('div',null,'simon-cliente-candidato');
        linha.append(elemento('strong',v.nomeCliente+' · Venda #'+v.id),elemento('small',new Date(v.dataVenda).toLocaleString('pt-BR',{timeZone:'America/Fortaleza'})+' · '+moeda(v.valorTotal)),
          elemento('small',v.itens.map(i=>i.quantidade+' × '+i.nomeProduto).join(' · ')));
        const btn=botao('Selecionar entrega #'+v.id,'simon-secundario',()=>acaoComercial(r,status,async()=>{
          const atual=await api('vendas/'+v.id);
          if(!entregaValida(atual)||atual.id!==v.id||atual.clienteId!==v.clienteId||atual.dataEntrega)throw Error('A entrega mudou ou já foi confirmada. Atualize a lista.');
          r.venda=atual;montarRevisaoEntrega(r);
        }));
        r.botoesLista.push(btn);linha.append(btn);lista.append(linha);
      }
      if(!encontrados.length)lista.append(elemento('p','Nenhuma entrega pendente correspondente. Confira o nome ou veja todas.'));
    };
    busca.oninput=()=>{r.termo=busca.value;render();r.controles=controles.slice(inicio);};
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao('Ver todas as entregas','simon-secundario',()=>{busca.value='';busca.oninput();}),
      botao('Atualizar entregas','simon-secundario',()=>acaoComercial(r,status,()=>carregarEntregasSimon(r))),
      botao('Cancelar entrega','simon-secundario',()=>cancelarRevisao(r)));
    b.append(lista,r.acoes);render();finalizarCartao(r,inicio);
  }
  function montarRevisaoEntrega(r){
    const inicio=redefinirCartao(r),b=r.balao,v=r.venda;
    b.append(elemento('h2','Conferir entrega','simon-sucesso'),elemento('strong',v.nomeCliente));
    const lista=elemento('dl',null,'simon-dados');
    campoResumo(lista,'Venda','#'+v.id);campoResumo(lista,'Data',new Date(v.dataVenda).toLocaleString('pt-BR',{timeZone:'America/Fortaleza'}));
    for(const i of v.itens)campoResumo(lista,i.nomeProduto,i.quantidade+' × '+i.modalidade);
    campoResumo(lista,'Total',moeda(v.valorTotal));campoResumo(lista,'Saldo a receber',moeda(v.saldoPendente));
    b.append(lista,elemento('small','Confirmar entrega não altera pagamento, estoque ou empréstimos. O pagamento é confirmado separadamente.'));
    const status=statusPendencia(b);
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao('Confirmar entrega','simon-primario',async()=>{
      if(!ativo||ocupado||revisao!==r||offline)return;
      if(!window.confirm('Confirma que entregou integralmente a venda #'+v.id+' de '+v.nomeCliente+'?'))return;
      try{guardarEntregaPendente(v.id);}catch(e){status.textContent=e.message;return;}
      r.id=v.id;r.tipo='confirmacao-entrega';bloquear(true);
      try{
        const d=await apiAssistente('entregas/'+v.id+'/confirmar','POST',{clienteId:v.clienteId,confirmado:true});
        if(d?.confirmado!==true)throw Error('Confirmação inesperada.');
        await consultarConfirmacaoEntrega(r);
      }catch(e){
        if(e.status===401||e.status===403)return login(e.message);
        montarRecuperacaoEntrega(r,e.message);
      }finally{bloquear(false);}
    }),botao('Voltar às entregas','simon-secundario',()=>montarListaEntregasSimon(r)),botao('Cancelar entrega','simon-secundario',()=>cancelarRevisao(r)));
    b.append(r.acoes);finalizarCartao(r,inicio);
  }
  async function consultarConfirmacaoEntrega(r){
    const v=await api('vendas/'+r.id);
    if(!entregaValida(v)||v.id!==r.id||(r.venda&&v.clienteId!==r.venda.clienteId)||!Number.isFinite(Date.parse(v.dataEntrega)))throw Error('Entrega ainda não confirmada pelo servidor. Confira o histórico; não houve reenvio.');
    apagarEntregaPendente(r.id);desativarRevisao();r.balao.replaceChildren(elemento('h2','✓ Entrega confirmada','simon-sucesso'),elemento('p',v.nomeCliente+' · Venda #'+v.id),elemento('small','Pagamento não alterado. Saldo a receber: '+moeda(v.saldoPendente)));
    if(v.saldoPendente>0){
      const btn=elemento('button','Conferir pagamento desta venda','simon-primario');btn.type='button';
      btn.onclick=async()=>{
        if(!ativo||ocupado||revisao||offline||!btn.isConnected)return;
        bloquear(true);
        try{await iniciarPagamentoEntrega(v,r.sugestao||{});}
        catch(e){if(e.status===401||e.status===403)return login(e.message);mensagemStatus(e.message);}
        finally{bloquear(false);}
      };
      linksConversa.push(btn);grupo?.links.push(btn);r.balao.append(btn);
    }
    figurinha(r.balao);mensagemStatus();atualizar();rolar();
  }
  async function iniciarPagamentoEntrega(v,sugestao){
    const atual=await api('vendas/'+v.id);
    if(!entregaValida(atual)||atual.id!==v.id||atual.clienteId!==v.clienteId||!Number.isFinite(Date.parse(atual.dataEntrega))||atual.saldoPendente<=0)throw Error('Não há pagamento pendente para esta entrega.');
    const busca=await apiAssistente('quitacoes/clientes/buscar','POST',{nome:atual.nomeCliente,telefone:null});
    const cliente=busca?.candidatos?.find(c=>c.id===atual.clienteId&&c.ativo===true);
    if(!cliente)throw Error('Não encontrei o cadastro ativo desta venda.');
    const identificacao={nome:atual.nomeCliente,telefone:null,clienteId:cliente.id,clienteConfirmado:true};
    const d=await apiAssistente('quitacoes/contas','POST',identificacao);
    if(d?.somenteConsulta!==true||d.cliente?.id!==cliente.id||!Array.isArray(d.contas))throw Error('Consulta de pagamento inválida.');
    const contas=d.contas.filter(c=>c.vendaId===atual.id&&registroValido({operacao:'quitacao'},c));
    if(contas.length!==1)throw Error('Não encontrei uma conta única para esta venda. Confira em A receber.');
    const {balao}=resposta(null,'simon-cartao simon-formulario-pedido');
    const r={tipo:'pendencia',operacao:'quitacao',pedido:{formaPagamento:sugestao.formaPagamento,valorPagamentoInformado:sugestao.valorPagamentoInformado??null},balao,cliente:d.cliente,identificacao,registros:contas,escolhido:contas[0],entregaVendaId:atual.id};
    revisao=r;montarDadosPendencia(r);
  }
  function montarRecuperacaoEntrega(r,erro=''){
    const inicio=redefinirCartao(r),b=r.balao;r.tipo='confirmacao-entrega';revisao=r;
    b.append(elemento('h2','Confira a entrega','simon-sucesso'),elemento('p','Venda #'+r.id+'. Consulte a confirmação antes de repetir.'));
    const status=statusPendencia(b);status.textContent=erro;
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao('Consultar confirmação','simon-primario',()=>acaoComercial(r,status,()=>consultarConfirmacaoEntrega(r))),
      botao('Já conferi no histórico','simon-secundario',()=>{
        if(ocupado||revisao!==r||!window.confirm('Conferiu a entrega manualmente? Nenhum registro será enviado.'))return;
        apagarEntregaPendente(r.id);desativarRevisao();b.replaceChildren(elemento('p','Conferência encerrada. Nenhum reenvio efetuado.'));atualizar();
      }));
    b.append(r.acoes);finalizarCartao(r,inicio);
  }
  async function mostrarOperacaoPendente(d) {
    const {balao}=resposta(null,'simon-cartao simon-formulario-pedido');
    const r={tipo:'pendencia',operacao:d.tipo,pedido:d.pedido,balao};
    revisao=r; montarBuscaPendencia(r);
    if(d.pedido?.cliente||d.pedido?.telefone){
      try{await buscarClientePendencia(r,d.pedido.cliente||'',d.pedido.telefone||'');montarBuscaPendencia(r);}
      catch(e){if(e.status===401)throw e;mensagemStatus('Não consegui buscar automaticamente. Use a busca ou a lista de clientes.');}
    }
  }
  function rotaPendencia(r,s){return regrasPendencia[r.operacao].rota+'/'+s;}
  function statusPendencia(b) {
    const s=elemento('p','','simon-ajuda');s.setAttribute('role','status');b.append(s);return s;
  }
  function campoPendencia(b,nome,valor='',op={}) {
    const l=elemento('label',null,'simon-campo-pedido'+(op.inteiro?' simon-campo-inteiro':''));
    const c=elemento(op.opcoes?'select':'input'); c.setAttribute('aria-label',nome);
    if(op.opcoes)for(const [v,t] of op.opcoes){const o=elemento('option',t);o.value=String(v);c.append(o);}
    else {c.type=op.tipo||'text'; if(op.maxLength)c.maxLength=op.maxLength;if(op.max!=null)c.max=op.max;if(op.min!=null)c.min=op.min;if(op.step)c.step=op.step;}
    c.value=String(valor??''); l.append(elemento('span',nome),c);b.append(l);controles.push(c);return c;
  }
  async function buscarClientePendencia(r,n,t) {
    if(!n&&!t)throw Error('Informe nome ou telefone.');
    const d=await apiAssistente(rotaPendencia(r,'clientes/buscar'),'POST',{nome:n||null,telefone:t||null});
    if(!Array.isArray(d?.candidatos))throw Error('Busca inválida.');
    r.nome=n;r.telefone=t;r.candidatos=d.candidatos;r.buscaMensagem=d.mensagem;r.cliente=null;
    return d;
  }
  function registroValido(r,c) {
    if(!Number.isSafeInteger(c.id)||c.id<=0)return false;
    return r.operacao==='quitacao'?Number.isFinite(c.saldoPendente)&&c.saldoPendente>0&&Number.isSafeInteger(c.vendaId):
      Number.isSafeInteger(c.saldo)&&c.saldo>0&&Number.isSafeInteger(c.produtoId);
  }
  async function escolherClientePendencia(r,c) {
    const dto={nome:r.nome||null,telefone:r.telefone||null,clienteId:c.id,clienteConfirmado:true};
    const chave=r.operacao==='quitacao'?'contas':'emprestimos';
    const d=await apiAssistente(rotaPendencia(r,chave),'POST',dto);
    if(d?.somenteConsulta!==true||d.cliente?.id!==c.id||!Array.isArray(d[chave]))throw Error('Consulta inválida.');
    r.cliente=d.cliente;r.identificacao=dto;r.registros=d[chave];
    const validos=r.registros.filter(x=>registroValido(r,x));
    if(validos.length===1){r.escolhido=validos[0];montarDadosPendencia(r);}
    else montarEscolhaPendencia(r);
  }
  function montarBuscaPendencia(r) {
    const inicio=redefinirCartao(r),b=r.balao,regra=regrasPendencia[r.operacao];
    b.append(elemento('h2',regra.titulo,'simon-sucesso'),elemento('small','Selecione um cliente cadastrado. Nenhuma baixa foi realizada.'));
    const campos=elemento('div',null,'simon-campos-pedido');
    const nome=campoPendencia(campos,'Buscar nome',r.nome??r.pedido?.cliente,{inteiro:true,maxLength:100});
    const tel=campoPendencia(campos,'Buscar telefone',r.telefone??r.pedido?.telefone,{inteiro:true,maxLength:40});
    b.append(campos);
    const s=statusPendencia(b);
    r.acoes=elemento('div',null,'simon-acoes');
    const atalhos=elemento('div',null,'simon-busca-acoes'),lista=elemento('div');
    atalhos.append(botao('Buscar cliente','simon-primario',()=>acaoComercial(r,s,async()=>{
      await buscarClientePendencia(r,nome.value.trim(),tel.value.trim());montarBuscaPendencia(r);
    })),montarListaClientes(r,lista,s,async c=>{
      const d=await buscarClientePendencia(r,c.nome,(/^\d{10,11}$/.test(String(c.telefone||'').replace(/\D/g,''))||/^55\d{10,11}$/.test(String(c.telefone||'').replace(/\D/g,'')))?c.telefone:'');
      if(!d.candidatos.some(x=>x.id===c.id&&x.ativo===true)){
        montarBuscaPendencia(r);mensagemStatus('Confira o cadastro encontrado antes de continuar.');return;
      }
      montarBuscaPendencia(r);
      await escolherClientePendencia(r,c);
    }));
    b.append(atalhos,lista,r.acoes);
    if(r.buscaMensagem)b.append(elemento('small',r.buscaMensagem));
    for(const c of r.candidatos||[]) {
      if(!Number.isSafeInteger(c.id)||c.id<=0||c.ativo!==true||typeof c.nome!=='string')continue;
      const linha=elemento('div',null,'simon-cliente-candidato');
      linha.append(elemento('strong',c.nome),elemento('small',c.telefoneMascarado||'Telefone não informado'));
      linha.append(botao('Selecionar '+c.nome,'simon-secundario',()=>acaoComercial(r,s,async()=>{
        await escolherClientePendencia(r,c);
      })));b.append(linha);
    }
    r.acoes.append(botao('Cancelar operação','simon-secundario',()=>cancelarRevisao(r)));
    finalizarCartao(r,inicio);
  }
  function montarEscolhaPendencia(r) {
    const inicio=redefinirCartao(r),b=r.balao,q=r.operacao==='quitacao';
    b.append(elemento('h2',q?'Contas em aberto':'Garrafões emprestados','simon-sucesso'),elemento('strong',r.cliente.nome));
    if(q&&Number.isFinite(r.pedido?.valorPagamentoInformado))
      b.append(elemento('small','Valor mencionado: '+moeda(r.pedido.valorPagamentoInformado)+'. Confira o valor efetivo.'));
    if(!q&&(r.pedido?.marcaDevolucao||r.pedido?.quantidadeDevolucao))
      b.append(elemento('small','Mencionado: '+(r.pedido.quantidadeDevolucao??'quantidade não informada')+' · '+(r.pedido.marcaDevolucao||'marca não informada')));
    let encontrados=0;
    for(const c of r.registros) {
      if(!Number.isSafeInteger(c.id)||c.id<=0)continue;
      if(q&&(!Number.isFinite(c.saldoPendente)||c.saldoPendente<=0||!Number.isSafeInteger(c.vendaId)))continue;
      if(!q&&(!Number.isSafeInteger(c.saldo)||c.saldo<=0||!Number.isSafeInteger(c.produtoId)))continue;
      encontrados++;
      const linha=elemento('div',null,'simon-cliente-candidato');
      linha.append(elemento('strong',q?'Venda #'+c.vendaId+' · '+moeda(c.saldoPendente):c.nomeProduto+' · '+c.saldo+' pendente(s)'),
        elemento('small',q?((c.tipoPendencia==='PixPendente'?'Pix pendente':'Fiado')+' · Conta #'+c.id+(c.dataVencimento?' · Vence '+String(c.dataVencimento).slice(0,10):'')):'Empréstimo #'+c.id+(c.dataEmprestimo?' · '+String(c.dataEmprestimo).slice(0,10):'')));
      linha.append(botao(q?'Selecionar conta #'+c.id:'Selecionar empréstimo #'+c.id,'simon-secundario',()=>{
        if(ocupado||revisao!==r)return;
        r.escolhido=c;montarDadosPendencia(r);
      }));b.append(linha);
    }
    if(!encontrados)b.append(elemento('p',q?'Não encontrei contas em aberto.':'Não encontrei empréstimos pendentes.'));
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao('Trocar cliente','simon-secundario',()=>montarBuscaPendencia(r)),
      botao('Cancelar operação','simon-secundario',()=>cancelarRevisao(r)));b.append(r.acoes);finalizarCartao(r,inicio);
  }
  function montarDadosPendencia(r) {
    const inicio=redefinirCartao(r),b=r.balao,q=r.operacao==='quitacao',c=r.escolhido;
    b.append(elemento('h2',q?'Conferir pagamento':'Conferir devolução','simon-sucesso'),elemento('strong',r.cliente.nome));
    const lista=elemento('dl',null,'simon-dados');
    campoResumo(lista,q?'Venda':'Empréstimo','#'+(q?c.vendaId:c.id));
    campoResumo(lista,q?'Saldo a receber':'Marca',q?moeda(c.saldoPendente):c.nomeProduto);
    if(!q)campoResumo(lista,'Saldo de garrafões',c.saldo);
    b.append(lista);
    const campos=elemento('div',null,'simon-campos-pedido');
    let valor,forma;
    if(q) {
      valor=campoPendencia(campos,'Valor realmente recebido (R$)',Number.isFinite(r.pedido?.valorPagamentoInformado)&&Math.round(r.pedido.valorPagamentoInformado*100)===Math.round(c.saldoPendente*100)?r.pedido.valorPagamentoInformado:'',{tipo:'number',min:.01,max:9999999999.99,step:'.01',inteiro:true});
      const op=[['','Selecionar…'],['2','Pix']];
      if(c.tipoPendencia!=='PixPendente')op.push(['1','Dinheiro']);
      forma=campoPendencia(campos,'Forma de pagamento',r.pedido?.formaPagamento==='pix'||(c.tipoPendencia==='PixPendente'&&r.pedido?.formaPagamento!=='dinheiro')?'2':r.pedido?.formaPagamento==='dinheiro'&&c.tipoPendencia!=='PixPendente'?'1':'',{opcoes:op,inteiro:true});
      b.append(elemento('small','Somente quitação integral. Para Pix, confira o extrato antes de confirmar.'));
    } else {
      valor=campoPendencia(campos,'Quantidade recebida',Number.isSafeInteger(r.pedido?.quantidadeDevolucao)&&r.pedido.quantidadeDevolucao>0&&r.pedido.quantidadeDevolucao<=c.saldo&&(!r.pedido.marcaDevolucao||r.pedido.marcaDevolucao.localeCompare(c.nomeProduto,'pt-BR',{sensitivity:'base'})===0)?r.pedido.quantidadeDevolucao:'',{tipo:'number',min:1,max:c.saldo,step:'1',inteiro:true});
      b.append(elemento('small','Confira fisicamente a marca do garrafão. Não registre promessa de devolução.'));
    }
    const l=elemento('label',null,'simon-confirmar-recebido');
    const check=elemento('input');check.type='checkbox';check.checked=false;
    check.setAttribute('aria-label',q?'Confirmo o recebimento integral':'Confirmo a marca e o recebimento físico');
    l.append(check,elemento('span',q?'Confirmo que recebi o valor integral informado.':'Confirmo a marca e que recebi fisicamente os garrafões.'));controles.push(check);
    b.append(campos,l);
    const s=statusPendencia(b);
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao(q?'Revisar quitação':'Revisar devolução','simon-primario',()=>acaoComercial(r,s,async()=>{
      if(!check.checked)throw Error('Confirme o recebimento real antes de revisar.');
      const n=Number(valor.value);
      if(!valor.value.trim()||!Number.isFinite(n)||n<=0)throw Error('Informe o valor ou quantidade recebida.');
      let dados;
      if(q) {
        if(!['1','2'].includes(forma.value))throw Error('Selecione a forma real do pagamento.');
        if(c.tipoPendencia==='PixPendente'&&forma.value!=='2')throw Error('Confira o Pix recebido.');
        if(Math.abs(n*100-Math.round(n*100))>1e-5||Math.round(n*100)!==Math.round(c.saldoPendente*100))
          throw Error('O valor deve corresponder ao saldo integral.');
        dados={contaId:c.id,valorRecebido:n,formaPagamento:Number(forma.value),recebido:true};
      } else {
        if(!Number.isSafeInteger(n)||n>c.saldo)throw Error('Informe quantidade inteira dentro do saldo.');
        dados={emprestimoId:c.id,produtoId:c.produtoId,saldoConferido:c.saldo,quantidade:n,recebido:true};
      }
      const d=await apiAssistente(rotaPendencia(r,'revisar'),'POST',{...r.identificacao,...dados});
      const regra=regrasPendencia[r.operacao],id=d?.[regra.id];
      if(!simonId(id)||d.somenteRevisao!==true||d.precisaConfirmar!==true||
        !Number.isSafeInteger(d.versao)||d.versao<=0||d.clienteId!==r.cliente.id||!Number.isFinite(Date.parse(d.expiraEm))||
        (q?(d.contaId!==c.id||d.vendaId!==c.vendaId||d.valor!==n||d.formaPagamento!==(forma.value==='2'?'Pix':'Dinheiro')):
        (d.emprestimoId!==c.id||d.produtoId!==c.produtoId||d.saldoPendente!==c.saldo||d.quantidade!==n||d.saldoPrevisto!==c.saldo-n)))
        throw Error('Revisão retornada não corresponde aos dados conferidos.');
      r.id=id;r.versao=d.versao;r.dados=d;r.tipo='revisao-pendente';montarConfirmacaoPendencia(r);
    })));
    if(!r.entregaVendaId)r.acoes.append(botao('Voltar à lista','simon-secundario',()=>montarEscolhaPendencia(r)));
    r.acoes.append(botao('Cancelar operação','simon-secundario',()=>cancelarRevisao(r)));b.append(r.acoes);finalizarCartao(r,inicio);
  }
  function montarConfirmacaoPendencia(r) {
    const inicio=redefinirCartao(r),b=r.balao,q=r.operacao==='quitacao',d=r.dados;
    b.append(elemento('h2',q?'Confirmação da quitação':'Confirmação da devolução','simon-sucesso'));
    const lista=elemento('dl',null,'simon-dados');
    campoResumo(lista,'Cliente',d.nomeCliente);
    campoResumo(lista,q?'Venda':'Empréstimo','#'+(q?d.vendaId:d.emprestimoId));
    if(q) {campoResumo(lista,'Valor',moeda(d.valor));campoResumo(lista,'Forma',d.formaPagamento);}
    else {campoResumo(lista,'Marca',d.nomeProduto);campoResumo(lista,'Recebidos',d.quantidade);campoResumo(lista,'Saldo após devolução',d.saldoPrevisto);}
    b.append(lista,elemento('small','Nenhuma baixa executada. A confirmação final é necessária.'));
    const s=statusPendencia(b);r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao(regrasPendencia[r.operacao].confirmar,'simon-primario',()=>registrarPendencia(r,s)),
      botao('Editar dados','simon-secundario',()=>acaoComercial(r,s,async()=>{
        await descartarServidor(r);r.tipo='pendencia';r.id=null;r.versao=null;montarDadosPendencia(r);
      })),botao('Cancelar operação','simon-secundario',()=>cancelarRevisao(r)));b.append(r.acoes);finalizarCartao(r,inicio);
  }
  function chaveOperacaoPendente(){return chaveConfirmacaoVenda()+':operacao';}
  function operacaoPendente() {
    try {const d=JSON.parse(localStorage.getItem(chaveOperacaoPendente())||'null');return d&&Object.hasOwn(regrasPendencia,d.operacao)&&simonId(d.id)?d:null;}catch{return null;}
  }
  function salvarOperacaoPendente(r) {
    const anterior=operacaoPendente();
    if(pendenciaVenda()||pendenciaDespesa()||pendenciaCompra()||pendenciaEntrega()||(anterior&&(anterior.id!==r.id||anterior.operacao!==r.operacao)))throw Error('Existe uma confirmação pendente. Confira antes de registrar outra operação.');
    const k=chaveOperacaoPendente(),v=JSON.stringify({operacao:r.operacao,id:r.id});
    localStorage.setItem(k,v);if(localStorage.getItem(k)!==v)throw Error('Não foi possível guardar a confirmação.');
  }
  function apagarOperacaoPendente(r) {
    try{const x=operacaoPendente();if(x?.id===r.id&&x.operacao===r.operacao)localStorage.removeItem(chaveOperacaoPendente());}catch{}
  }
  function concluirPendencia(r,d) {
    const regra=regrasPendencia[r.operacao],obj=d?.[regra.objeto],id=d?.[regra.registro];
    if(d?.[regra.id]!==r.id||d.idSincronizacao!==r.id||!Number.isSafeInteger(id)||id<=0||
       !obj||obj.id!==id||obj.idSincronizacao!==r.id||d.finalizado!==true||!['registrada','ja_registrada'].includes(d.situacao))
      throw Error('Confirmação inesperada. Consulte o registro antes de repetir.');
    const q=r.operacao==='quitacao';
    if(q?(!Number.isFinite(obj.valor)||obj.valor<=0||!Number.isSafeInteger(obj.vendaId)||obj.vendaId<=0):
      (!Number.isSafeInteger(obj.quantidade)||obj.quantidade<=0||!Number.isSafeInteger(obj.emprestimoId)||obj.emprestimoId<=0))
      throw Error('Comprovante incompleto. Consulte o registro.');
    const revisado=r.dados;
    if(revisado&&(q?(obj.valor!==revisado.valor||obj.vendaId!==revisado.vendaId):
      (obj.quantidade!==revisado.quantidade||obj.emprestimoId!==revisado.emprestimoId||obj.produtoId!==revisado.produtoId||
       obj.clienteId!==revisado.clienteId)))throw Error('Comprovante diferente da revisão. Consulte o registro.');
    apagarOperacaoPendente(r);desativarRevisao();r.balao.replaceChildren();
    r.balao.append(elemento('h2',r.operacao==='quitacao'?'✓ Quitação registrada':'✓ Devolução registrada','simon-sucesso'),
      elemento('p',r.operacao==='quitacao'?'Pagamento #'+id+' · '+moeda(obj.valor):'Devolução #'+id+' · '+obj.quantidade+' garrafão(ões)'),
      elemento('small','Registro confirmado pelo servidor.'));figurinha(r.balao);
    if(typeof atualizarLocal==='function')atualizarLocal().catch(()=>{});
    mensagemStatus();atualizar();rolar();
  }
  async function registrarPendencia(r,s) {
    if(!ativo||ocupado||revisao!==r||offline||r.tipo!=='revisao-pendente')return;
    if(Date.now()>=Date.parse(r.dados.expiraEm)){s.textContent='Revisão expirada. Edite os dados para revisar novamente.';return;}
    try{salvarOperacaoPendente(r);}catch(e){s.textContent=e.message;return;}
    bloquear(true);r.tipo='confirmacao-pendente';
    try{
      concluirPendencia(r,await apiAssistente(rotaPendencia(r,'registrar'),'POST',
        {[regrasPendencia[r.operacao].id]:r.id,versao:r.versao,confirmado:true},45000));
    }catch(e){
      if(e.status===401)return login(e.message);
      montarRecuperacaoPendencia(r,e.message);
    }finally{bloquear(false);}
  }
  function montarRecuperacaoPendencia(r,erro) {
    const inicio=redefinirCartao(r),b=r.balao;r.tipo='confirmacao-pendente';revisao=r;
    b.append(elemento('h2','Confira o registro da '+r.operacao,'simon-sucesso'),
      elemento('p','Não reenvie a operação. Consulte a confirmação ou confira o histórico.'),elemento('small','Identificador: '+r.id));
    const s=statusPendencia(b);s.textContent=erro||'';
    r.acoes=elemento('div',null,'simon-acoes');
    r.acoes.append(botao('Consultar confirmação','simon-primario',()=>acaoComercial(r,s,async()=>{
      try{concluirPendencia(r,await apiAssistente(rotaPendencia(r,'confirmacoes/'+r.id),'GET'));}
      catch(e){if(e.status===404)throw Error('Ainda não localizada. Isso não comprova falha. Confira o histórico antes de repetir.');throw e;}
    })),botao('Já conferi no histórico','simon-secundario',()=>{
      if(ocupado||revisao!==r||!window.confirm('Conferiu e resolveu esta operação manualmente? Nenhum registro será enviado.'))return;
      apagarOperacaoPendente(r);desativarRevisao();b.replaceChildren(elemento('p','Conferência encerrada. Nenhum reenvio efetuado.'));atualizar();
    }));b.append(r.acoes);finalizarCartao(r,inicio);
  }

  // Recorte realizado exclusivamente no navegador. O bitmap original
  // permanece em memória somente enquanto o seletor estiver aberto.
  function fecharRecorte() {
    const anterior = sessaoRecorte;
    sessaoRecorte = null;
    anterior?.bitmap?.close();
    canvasRecorte.width = canvasRecorte.height = 1;
    aplicarRecorte.disabled = inteiroRecorte.disabled = true;
    if (dialogRecorte.open) dialogRecorte.close();
    if (ativo && anterior) atualizar();
  }

  function imagemInteira() {
    return { x1: 0, y1: 0, x2: 1, y2: 1 };
  }

  function desenharRecorte(r) {
    if (sessaoRecorte !== r || !r.base) return;
    const w = canvasRecorte.width, h = canvasRecorte.height;
    const x = r.ret.x1 * w, y = r.ret.y1 * h;
    const largura = (r.ret.x2 - r.ret.x1) * w, altura = (r.ret.y2 - r.ret.y1) * h;
    const ctx = canvasRecorte.getContext('2d');
    ctx.drawImage(r.base, 0, 0);
    ctx.fillStyle = 'rgba(4, 27, 44, .65)';
    ctx.fillRect(0, 0, w, y);
    ctx.fillRect(0, y + altura, w, h - y - altura);
    ctx.fillRect(0, y, x, altura);
    ctx.fillRect(x + largura, y, w - x - largura, altura);
    ctx.strokeStyle = '#54e1ff';
    ctx.lineWidth = Math.max(2, Math.max(w, h) / 260);
    ctx.strokeRect(x, y, largura, altura);
    for (const [k, campoBorda] of Object.entries(bordas))
      campoBorda.value = Math.round(r.ret[k] * 100);
    const recorte = simonAreaRecorte(r.ret, r.bitmap.width, r.bitmap.height);
    statusRecorte.textContent = recorte ? 'Área selecionada: ' + recorte.w + ' × ' + recorte.h + ' px' :
      'Selecione uma área maior para preservar a legibilidade.';
    aplicarRecorte.disabled = r.aplicando || !recorte;
    inteiroRecorte.disabled = r.aplicando;
    for (const b of Object.values(bordas)) b.disabled = r.aplicando;
  }

  recortar.onclick = async () => {
    if (!ativo || ocupado || revisao || lendoImagem || !selecionado || sessaoRecorte) return;
    const r = { anexo: selecionado, ret: selecionado.recorte ? { ...selecionado.recorte } : imagemInteira(),
      bitmap: null, base: null, inicio: null, ponteiro: null, aplicando: false };
    sessaoRecorte = r;
    statusRecorte.textContent = 'Abrindo a imagem…';
    aplicarRecorte.disabled = inteiroRecorte.disabled = true;
    for (const b of Object.values(bordas)) b.disabled = true;
    atualizar();
    try {
      dialogRecorte.showModal();
      const bmp = await createImageBitmap(r.anexo.original);
      if (!ativo || sessaoRecorte !== r) { bmp.close(); return; }
      r.bitmap = bmp;
      if (bmp.width * bmp.height > simonLimitePixels) throw Error('Imagem muito grande para recortar.');
      const escala = Math.min(1, 1100 / Math.max(bmp.width, bmp.height));
      r.base = document.createElement('canvas');
      r.base.width = Math.max(1, Math.round(bmp.width * escala));
      r.base.height = Math.max(1, Math.round(bmp.height * escala));
      r.base.getContext('2d').drawImage(bmp, 0, 0, r.base.width, r.base.height);
      canvasRecorte.width = r.base.width;
      canvasRecorte.height = r.base.height;
      desenharRecorte(r);
    } catch {
      if (sessaoRecorte === r) {
        fecharRecorte();
        mensagemStatus('Não consegui abrir o recorte. A imagem anexada foi preservada.');
      }
    }
  };

  function pontoRecorte(e) {
    const b = canvasRecorte.getBoundingClientRect();
    return { x: Math.min(1, Math.max(0, (e.clientX - b.left) / Math.max(b.width, 1))),
      y: Math.min(1, Math.max(0, (e.clientY - b.top) / Math.max(b.height, 1))) };
  }
  canvasRecorte.onpointerdown = e => {
    const r = sessaoRecorte;
    if (!r?.bitmap || r.aplicando || r.ponteiro !== null || (e.pointerType === 'mouse' && e.button !== 0)) return;
    e.preventDefault();
    r.inicio = pontoRecorte(e);
    r.ponteiro = e.pointerId;
    r.anterior = { ...r.ret };
    canvasRecorte.setPointerCapture(e.pointerId);
  };
  canvasRecorte.onpointermove = e => {
    const r = sessaoRecorte;
    if (!r?.inicio || r.ponteiro !== e.pointerId || r.aplicando) return;
    const p = pontoRecorte(e);
    r.ret = { x1: Math.min(p.x, r.inicio.x), y1: Math.min(p.y, r.inicio.y),
      x2: Math.max(p.x, r.inicio.x), y2: Math.max(p.y, r.inicio.y) };
    desenharRecorte(r);
  };
  canvasRecorte.onpointerup = e => {
    const r = sessaoRecorte;
    if (!r?.inicio || r.ponteiro !== e.pointerId) return;
    canvasRecorte.onpointermove(e);
    if (!simonAreaRecorte(r.ret, r.bitmap.width, r.bitmap.height)) r.ret = r.anterior;
    r.inicio = null;
    r.ponteiro = null;
    desenharRecorte(r);
  };
  canvasRecorte.onpointercancel = canvasRecorte.onlostpointercapture = e => {
    const r = sessaoRecorte;
    if (!r?.inicio || r.ponteiro !== e.pointerId) return;
    r.ret = r.anterior;
    r.inicio = null;
    r.ponteiro = null;
    desenharRecorte(r);
  };
  for (const [k, b] of Object.entries(bordas)) b.oninput = () => {
    const r = sessaoRecorte;
    if (!r?.bitmap || r.aplicando) return;
    const v = Number(b.value) / 100;
    const outro = k[0] + (k[1] === '1' ? '2' : '1');
    r.ret[k] = k[1] === '1' ? Math.min(v, r.ret[outro] - .01) : Math.max(v, r.ret[outro] + .01);
    r.ret[k] = Math.max(0, Math.min(1, r.ret[k]));
    desenharRecorte(r);
  };
  inteiroRecorte.onclick = () => {
    const r = sessaoRecorte;
    if (!r?.bitmap || r.aplicando) return;
    r.ret = imagemInteira();
    desenharRecorte(r);
  };
  $('#simonFecharRecorte').onclick = $('#simonCancelarRecorte').onclick = fecharRecorte;
  dialogRecorte.addEventListener('cancel', e => { e.preventDefault(); fecharRecorte(); });
  dialogRecorte.addEventListener('close', () => { if (sessaoRecorte && !dialogRecorte.open) fecharRecorte(); });

  aplicarRecorte.onclick = async () => {
    const r = sessaoRecorte;
    if (!ativo || !r?.bitmap || r.aplicando || r.anexo !== selecionado) return;
    const area = simonAreaRecorte(r.ret, r.bitmap.width, r.bitmap.height);
    if (!area) return;
    r.aplicando = true;
    desenharRecorte(r);
    statusRecorte.textContent = 'Preparando recorte…';
    const inteira = area.x === 0 && area.y === 0 && area.w === r.bitmap.width && area.h === r.bitmap.height;
    const saida = document.createElement('canvas');
    try {
      // Recorta nas dimensões reais, sem reduzir para a miniatura.
      saida.width = area.w;
      saida.height = area.h;
      saida.getContext('2d').drawImage(r.bitmap, area.x, area.y, area.w, area.h, 0, 0, area.w, area.h);
      let final = r.anexo.original;
      if (!inteira) {
        let blob = await simonBlobRecorte(saida, 'image/png');
        if (!blob || blob.size > 5 * 1024 * 1024) blob = await simonBlobRecorte(saida, 'image/jpeg', .95);
        if (!blob || !blob.size || blob.size > 5 * 1024 * 1024)
          throw Error('O recorte ainda excede 5 MB. Selecione uma área menor.');
        const nome = r.anexo.original.name.replace(/\.[^.]+$/, '');
        final = new File([blob], 'Recorte-' + nome + (blob.type === 'image/png' ? '.png' : '.jpg'), { type: blob.type });
      }
      if (!ativo || sessaoRecorte !== r || r.anexo !== selecionado) return;
      const escala = Math.min(1, 960 / Math.max(area.w, area.h));
      miniatura.width = Math.max(1, Math.round(area.w * escala));
      miniatura.height = Math.max(1, Math.round(area.h * escala));
      miniatura.getContext('2d').drawImage(saida, 0, 0, miniatura.width, miniatura.height);
      selecionado = { original: r.anexo.original, arquivo: final, nome: final.name, recorte: inteira ? null : { ...r.ret } };
      nomeArquivo.textContent = final.name;
      estadoAnexo.textContent = inteira ? 'Imagem original selecionada' : 'Recorte aplicado — somente a área selecionada será enviada';
      recortar.innerHTML = icone('recortar') + ' ' + (inteira ? 'Recortar' : 'Recortar novamente');
      fecharRecorte();
      mensagemStatus();
      atualizar();
    } catch (e) {
      if (ativo && sessaoRecorte === r) {
        r.aplicando = false;
        desenharRecorte(r);
        statusRecorte.textContent = e.message || 'Não consegui preparar o recorte. A imagem anterior foi preservada.';
      }
    } finally {
      saida.width = saida.height = 1;
    }
  };

  function detalhesOcr(balao, titulo, texto) {
    const detalhes = elemento('details', null, 'simon-detalhes');
    detalhes.append(elemento('summary', titulo), elemento('p', texto, 'simon-texto-comercial'));
    balao.append(detalhes);
  }

  function mostrarOcr(d, legenda) {
    if (!simonOcrValido(d))
      throw Error('A API não retornou uma extração válida para revisão.');
    const { balao } = resposta(null, 'simon-cartao');
    const r = { tipo: 'ocr' };
    revisao = r;
    balao.append(elemento('h2', '✓ Texto extraído com sucesso!', 'simon-sucesso'));
    balao.append(elemento('p', 'Confira e corrija o texto antes de preparar a prévia. Nenhum conteúdo foi enviado ao Gemini.', 'simon-ajuda'));
    if (legenda) balao.append(elemento('small', 'A legenda da imagem não foi incorporada automaticamente. Acrescente-a ao texto apenas se fizer parte do pedido.'));
    r.editor = elemento('textarea', null, 'simon-editor-ocr');
    r.editor.value = d.partes || /(?:^|\n)\s*(?:Hoje|Ontem|\d{1,2}[\/.-]\d{1,2}(?:[\/.-]\d{2,4})?)\s*(?:\n|$)/i.test(d.textoOriginal) || (d.textoOriginal.match(/\b\d{1,2}:\d{2}\b/g) || []).length > 1 ? d.textoOriginal : d.textoLimpo;
    r.editor.rows = 5;
    r.editor.maxLength = 20000;
    r.editor.setAttribute('aria-label', 'Corrigir texto extraído');
    r.editor.spellcheck = false;
    r.editor.oninput = atualizar;
    balao.append(r.editor);
    r.contagem = elemento('small', '');
    balao.append(r.contagem);
    detalhesOcr(balao, 'Ver texto original do OCR', d.textoOriginal);
    if (d.partes) balao.append(elemento('small', 'Print lido em ' + d.partes + ' faixas. Confira datas, horários e repetições nas bordas. Todo o texto será protegido novamente na prévia.'));
    else detalhesOcr(balao, 'Ver proteção automática inicial', d.textoProtegido);
    const tipos = d.dadosIdentificados.map(x => x?.tipo).filter(x => typeof x === 'string');
    if (!d.partes) balao.append(elemento('small', tipos.length ? 'Dados detectados inicialmente: ' + tipos.join(', ') + '. A proteção será refeita após a edição.' :
      'Nenhum dado pessoal detectado automaticamente. Revise o texto mesmo assim.'));
    r.acoes = elemento('div', null, 'simon-acoes');
    r.preparar = botao('Preparar prévia', 'simon-primario', () => prepararOcr(r));
    const copiar = botao('Copiar texto', 'simon-secundario', async () => {
      try { await navigator.clipboard.writeText(r.editor.value); mensagemStatus('Texto copiado.'); }
      catch { mensagemStatus('Não consegui copiar. Selecione o texto para copiar manualmente.'); }
    });
    r.acoes.append(r.preparar, copiar, botao('Descartar', 'simon-secundario', () => cancelarRevisao(r)));
    balao.append(r.acoes);
    atualizar();
    rolar();
  }

  async function extrairImagem(arquivoOriginal, legenda) {
    bloquear(true);
    const progresso = resposta('Imagem recebida! Vou extrair o texto…');
    try {
      // Envia o arquivo escolhido (original ou recortado), não a miniatura nem multipart.
      let d;
      const bmp = await createImageBitmap(arquivoOriginal);
      try {
        const faixas = simonFaixasImagem(bmp.width,bmp.height,arquivoOriginal.size);
        if (!faixas.length) d = await apiAssistente('imagens/extrair', 'POST', arquivoOriginal, 60000, arquivoOriginal.type);
        else {
          const resultados = [];
          for (const [i, faixa] of faixas.entries()) {
            if (!ativo) return;
            progresso.balao.textContent = 'Lendo print longo: parte ' + (i+1) + ' de ' + faixas.length + '…';
            const canvas = document.createElement('canvas');
            canvas.width = bmp.width; canvas.height = faixa.h;
            let blob;
            try {
              canvas.getContext('2d').drawImage(bmp,0,faixa.y,bmp.width,faixa.h,0,0,bmp.width,faixa.h);
              blob = await simonBlobRecorte(canvas,'image/png');
              if (!blob || blob.size > 5*1024*1024) blob = await simonBlobRecorte(canvas,'image/jpeg',.94);
              if (!blob || !blob.size || blob.size > 5*1024*1024) throw Error('Uma faixa excede 5 MB.');
            } finally { canvas.width = canvas.height = 1; }
            const parte = await apiAssistente('imagens/extrair','POST',blob,60000,blob.type);
            if (!simonOcrValido(parte)) throw Error('Uma faixa não pôde ser lida. Recorte o print e tente novamente.');
            resultados.push(parte);
          }
          d = simonJuntarOcr(resultados);
        }
      } finally { bmp.close(); }
      if (!ativo) return;
      progresso.linha.remove();
      mostrarOcr(d, legenda);
    } catch (e) {
      if (e.status === 401) return login(e.message);
      if (ativo) {
        if (!progresso.linha.isConnected) conversa.append(progresso.linha);
        progresso.balao.replaceChildren(elemento('p', e.message), elemento('small',
          'Nenhuma interpretação foi iniciada. Anexe a imagem novamente ou digite o pedido.'));
        if (legenda) campo.value = legenda;
      }
    } finally { bloquear(false); if (ativo) rolar(); }
  }

  async function prepararOcr(r) {
    if (!ativo || ocupado || revisao !== r) return;
    if (offline) { mensagemStatus('Conecte-se para preparar a prévia.'); return; }
    const texto = r.editor.value.trim();
    if (!texto || texto.length > simonLimiteTextoOcr) { atualizar(); return; }
    bloquear(true);
    const progresso = resposta('Preparando o texto revisado para autorização…');
    try {
      const {d, anteriores} = await prepararContexto(texto, true);
      if (!ativo) return;
      conferirPrevia(d);
      desativarRevisao();
      r.editor.disabled = true;
      r.acoes.replaceChildren(elemento('small', 'Texto revisado. Prévia preparada abaixo.'));
      progresso.linha.remove();
      mostrarPrevia(d, texto, anteriores, true);
    } catch (e) {
      if (e.status === 401) return login(e.message);
      if (ativo) {
        if (!progresso.linha.isConnected) conversa.append(progresso.linha);
        progresso.balao.replaceChildren(elemento('p', e.message), elemento('small',
          'Corrija o texto extraído e tente novamente quando desejar.'));
      }
    } finally { bloquear(false); if (ativo) rolar(); }
  }

  form.addEventListener('submit', async e => {
    e.preventDefault();
    e.stopPropagation();
    const texto = campo.value.trim();
    if (!ativo || ocupado || revisao || lendoImagem || sessaoRecorte || (!texto && !selecionado)) return;
    const imagemRevisada = rascunhoImagem && !selecionado;
    const maximo = imagemRevisada ? simonLimiteTextoOcr : 4000;
    if (texto.length > maximo) { mensagemStatus('Informe até ' + maximo + ' caracteres.'); return; }
    if (offline) { mensagemStatus('A conexão é necessária para preparar um pedido ou extrair uma imagem.'); return; }
    const linha = elemento('div', null, 'simon-mensagem simon-usuario');
    const balao = elemento('div', null, 'simon-balao');
    if (texto) balao.append(elemento('p', texto));
    const imagemOriginal = selecionado?.arquivo;
    if (selecionado) {
      const img = elemento('canvas', null, 'simon-foto');
      img.setAttribute('role', 'img');
      img.setAttribute('aria-label', 'Imagem anexada à conversa');
      img.width = miniatura.width;
      img.height = miniatura.height;
      img.getContext('2d').drawImage(miniatura, 0, 0);
      balao.append(img, elemento('small', selecionado.nome, 'simon-arquivo-nome'));
      removerAnexo();
    }
    const agora = new Date();
    const hora = elemento('time', agora.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit', timeZone: 'America/Fortaleza' }));
    hora.dateTime = agora.toISOString();
    balao.append(hora);
    linha.append(balao);
    iniciarTurno();
    adicionarLinha(linha);
    campo.value = '';
    rascunhoImagem = false; campo.maxLength = 4000;
    mensagemStatus();
    if (imagemOriginal) {
      await extrairImagem(imagemOriginal, texto);
      return;
    }
    bloquear(true);
    const administracao = !imagemRevisada ? simonAdministracaoLocal(texto) : null;
    const comandoAdmin = /\b(?:cadastr\w*|edit\w*|atualiz\w*|reajust\w*|alter\w*|aument\w*|reduz\w*|corrig\w*|mud\w*)\b.*\b(?:clientes?|precos?|valores?|telefone|endereco|trocas?)\b/.test(simonNormalizarConsulta(texto));
    const consulta = !imagemRevisada && !administracao && !comandoAdmin ? simonConsultaLocal(texto) : null;
    const sugestao = !imagemRevisada && !consulta && !administracao && !comandoAdmin ? simonSugestaoLocal(texto) : null;
    const progresso = resposta(consulta?'Consultando o Simon Águas…':'Preparando sua mensagem…',consulta?'simon-cartao':'');
    try {
      if(administracao){
        historico=[];
        await mostrarAdministracao(administracao);
        progresso.linha.remove();
        return;
      }
      if(consulta){
        historico=[];
        await mostrarConsultaReal(consulta,progresso.balao);
        return;
      }
      if(sugestao){
        progresso.linha.remove();historico=[];
        if(sugestao.tipo==='despesa')await mostrarDespesa(sugestao.despesa,texto,false);
        else if(sugestao.tipo==='compra')await mostrarCompra(sugestao.compra,false);
        else if(sugestao.tipo==='entrega')await mostrarEntrega(sugestao.entrega);
        else if(sugestao.tipo==='quitacao')await mostrarOperacaoPendente(sugestao);
        return;
      }
      const {d, anteriores} = await prepararContexto(texto, imagemRevisada);
      if (!ativo) return;
      progresso.linha.remove();
      if (d?.tipo === 'conversa' && d.local === true && d.somenteRevisao === true &&
          typeof d.resposta === 'string' && d.resposta.trim()) {
        respostaConversacional(d.resposta);
      } else {
        mostrarPrevia(d, texto, anteriores, imagemRevisada);
      }
    } catch (e) {
      if (e.status === 401) return login(e.message);
      if (ativo) {
        if (!progresso.linha.isConnected) conversa.append(progresso.linha);
        progresso.balao.replaceChildren(elemento('p', e.message), elemento('small', (consulta||administracao)?'Não foi possível preparar a consulta ou revisão. Nenhum registro foi alterado.':'A interpretação não foi iniciada. Confira o texto e tente novamente quando desejar.'));
        recuperarTexto({texto, imagem:imagemRevisada});
      }
    } finally { bloquear(false); if (ativo) rolar(); }
  });
  const pendenteVenda=pendenciaVenda();
  if (pendenteVenda) {
    iniciarTurno();
    const { balao }=resposta(null,'simon-cartao');
    montarRecuperacaoVenda({tipo:'confirmacao',id:pendenteVenda,balao});
  } else {
    const op=operacaoPendente();
    if(op){iniciarTurno();const {balao}=resposta(null,'simon-cartao');montarRecuperacaoPendencia({...op,balao});}
    else if(pendenciaDespesa()){iniciarTurno();const {balao}=resposta(null,'simon-cartao');montarRecuperacaoDespesa({id:pendenciaDespesa(),balao});}
    else if(pendenciaCompra()){iniciarTurno();const {balao}=resposta(null,'simon-cartao');montarRecuperacaoCompra({id:pendenciaCompra(),balao});}
    else if(pendenciaEntrega()){iniciarTurno();const {balao}=resposta(null,'simon-cartao');montarRecuperacaoEntrega({id:pendenciaEntrega(),balao});}
  }
  atualizar();
  atualizarCota();
}

// Converte a seleção normalizada em coordenadas reais, sem permitir
// dimensões negativas, regiões fora da imagem ou seleções minúsculas.
function simonAreaRecorte(ret, largura, altura) {
  if (!Number.isInteger(largura) || !Number.isInteger(altura) || largura <= 0 || altura <= 0 ||
      !['x1', 'x2', 'y1', 'y2'].every(k => Number.isFinite(ret?.[k]))) return null;
  const x = Math.max(0, Math.min(largura, Math.floor(ret.x1 * largura)));
  const y = Math.max(0, Math.min(altura, Math.floor(ret.y1 * altura)));
  const fimX = Math.max(0, Math.min(largura, Math.ceil(ret.x2 * largura)));
  const fimY = Math.max(0, Math.min(altura, Math.ceil(ret.y2 * altura)));
  const w = fimX - x, h = fimY - y;
  return w >= Math.min(32, largura) && h >= Math.min(32, altura) ? { x, y, w, h } : null;
}
function simonBlobRecorte(canvas, tipo, qualidade) {
  return new Promise(resolve => canvas.toBlob(resolve, tipo, qualidade));
}
