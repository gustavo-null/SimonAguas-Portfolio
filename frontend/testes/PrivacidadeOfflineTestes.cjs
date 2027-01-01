const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const path = require('node:path');
const src = fs.readFileSync(path.join(__dirname, '../public/app.js'), 'utf8');
const trecho = src.slice(src.indexOf('function minimizarDadosOffline('), src.indexOf('try {\n  local = revisarCache'));
const ctx = vm.createContext({});
vm.runInContext(trecho, ctx);
const agora = Date.now(), expiraEm = new Date(agora + 60000).toISOString();
const dados = {clientes:[{id:1,nome:'Pessoa fictícia',telefone:'00000000000',endereco:'privado',pontoReferencia:'privado'}],
  produtos:[{id:2,nome:'Água teste',ativo:true,precoTroca:10,precoCompleto:20,adicionalTransferencia:1,custo:8}],
  contasReceber:[{id:3,vendaId:4,vendaIdSincronizacao:'teste',clienteId:1,nomeCliente:'Pessoa fictícia',saldoPendente:10,valorTotal:14}],
  emprestimos:[{telefone:'privado'}]};
const fila = [{rota:'sincronizacao/vendas',dados:{idSincronizacao:'teste'}}];
const local = {usuario:'operador-demo',sessao:{usuario:'operador-demo',expiraEm,trocaObrigatoria:false},quando:agora,dados,fila};
const minimo = JSON.parse(JSON.stringify(ctx.minimizarDadosOffline(dados)));
assert.deepEqual(minimo.clientes,[{id:1,nome:'Pessoa fictícia'}]);
assert.equal(minimo.produtos[0].precoTroca,10);
assert.equal(minimo.produtos[0].custo,undefined);
assert.equal(minimo.contasReceber[0].vendaIdSincronizacao,'teste');
assert.equal(minimo.contasReceber[0].valorTotal,undefined);
assert.equal(minimo.emprestimos,undefined);
assert.equal(ctx.snapshotValido(local,'operador-demo',agora),true);
assert.equal(ctx.snapshotValido(local,'outra-conta',agora),false);
assert.equal(ctx.snapshotValido(local,'operador-demo',agora+60000),false);
assert.equal(ctx.snapshotValido({...local,quando:agora-28800000},'operador-demo',agora),false);
assert.equal(ctx.snapshotValido({...local,sessao:{usuario:'operador-demo'}},'operador-demo',agora),false);
assert.equal(ctx.snapshotValido({...local,sessao:{...local.sessao,trocaObrigatoria:true}},'operador-demo',agora),false);
const legado = ctx.revisarCache({...local,sessao:{usuario:'operador-demo'}});
assert.equal(legado.dados,undefined);
assert.equal(legado.sessao,undefined);
assert.deepEqual(JSON.parse(JSON.stringify(legado.fila)),fila);
assert.equal(ctx.revisarCache({...local,fila:[],sessao:null}),null);
assert.equal(ctx.revisarCache(local).dados.clientes[0].telefone,undefined);
console.log('OK: minimização, isolamento, expiração de sessão e preservação da fila legada.');
