const assert=require('node:assert/strict'), vm=require('node:vm'), fs=require('node:fs');
const code=fs.readFileSync(require('node:path').resolve(__dirname,'../public/app.js'),'utf8');
const els=new Map(), chamadas=[], respostas=[], timers=new Set(), navegacoes=[];
let dimensao={width:100,height:200}, leituras=0, dadosCota={requisicoesHoje:44,requisicoesRestantesHoje:406,limiteRequisicoesPorDia:450};
let secao={classe:'simon-assistente'};
function no(tag='') {
 const n={tag,children:[],value:'',hidden:false,disabled:false,style:{},textContent:'',innerHTML:'',scrollHeight:44,isConnected:true,
 append(...a){for(const c of a){c.parent=this;c.isConnected=true;this.children.push(c)}}, replaceChildren(...a){this.children=[];this.append(...a)},
 remove(){this.isConnected=false;if(this.parent)this.parent.children=this.parent.children.filter(c=>c!==this)},
 closest(s){return s==='.simon-assistente'?secao:null},setAttribute(k,v){this[k]=v},removeAttribute(k){delete this[k]},addEventListener(k,f){if(k==='close')this.closeEvent=f;else this[k]=f},getContext(){return {drawImage(){},fillRect(){},strokeRect(){}}},focus(){},click(){},files:[],showModal(){this.open=true},close(){this.open=false;this.closeEvent?.()},setPointerCapture(){},getBoundingClientRect(){return {left:0,top:0,width:100,height:200}},toBlob(callback,tipo){callback(new Blob(['recorte'],{type:tipo}))}};
 Object.defineProperty(n,'innerHTML',{get(){return this._html||''},set(v){this._html=v;this.children=[]}});
 Object.defineProperty(n,'textContent',{get(){return this.children.length?this.children.map(x=>x.textContent).join(''):this._texto||''},set(v){this._texto=String(v);this.children=[]}});
 return n;
}
const storage=new Map(), consultasHttp=[];
const clientesConsulta=[{id:2,nome:'João Teste',telefone:null,ativo:true},{id:4,nome:'Inativo',ativo:false}];
const dadosConsulta={
  'despesas/categorias':[{id:1,nome:'Combustível',ativo:true},{id:2,nome:'Compra de água',ativo:true},{id:3,nome:'Inativa',ativo:false},{id:4,nome:'Manutenção',ativo:true}],
  'relatorios/diario':{totalVendido:36,totalRecebido:18,totalDespesas:0,saldoCaixa:18,lucroEstimado:null},
  'relatorios/mensal':{totalVendido:100,totalRecebido:40,totalDespesas:10,saldoCaixa:30,lucroEstimado:20},
  'contasreceber':[{clienteId:2,nomeCliente:'João Teste',saldoPendente:12,tipoPendencia:'PixPendente'},{clienteId:2,nomeCliente:'João Teste',saldoPendente:6,tipoPendencia:'Fiado'}],
  'clientes/2':{id:2,nome:'João Teste',ativo:true},
  'contasreceber?clienteId=2':[{clienteId:2,saldoPendente:12,tipoPendencia:'PixPendente'}],
  'emprestimos?clienteId=2':[{clienteId:2,nomeProduto:'Demoágua',saldo:1}],
  'emprestimos':[{clienteId:2,nomeCliente:'João Teste',nomeProduto:'Demoágua',saldo:1}],
  'produtos':[{id:1,nome:'Testeágua',ativo:true,controlaEstoque:true},{id:2,nome:'Demoágua',ativo:true,controlaEstoque:false}],
  'estoque':[{produtoId:1,tipo:'Entrada',quantidade:30},{produtoId:1,tipo:'Saida',quantidade:3}],
  'entregas':[{venda:{id:32,nomeCliente:'João Teste',entregaAcompanhada:true,dataEntrega:null}},{venda:{id:33,entregaAcompanhada:true,dataEntrega:'2026-12-30T10:00:00Z'}}],
  'vendas?clienteId=2':[{id:23,clienteId:2,valorTotal:12,dataVenda:'2026-12-30T15:00:00Z'}]
};
const ctx=vm.createContext({crypto:require('node:crypto').webcrypto,localStorage:{getItem:k=>storage.get(k)??null,setItem:(k,v)=>storage.set(k,v),removeItem:k=>storage.delete(k)},moeda:n=>n.toLocaleString('pt-BR',{style:'currency',currency:'BRL'}),$:s=>els.get(s),icone:()=>'',exibir:html=>{for(const m of html.matchAll(/id="([^"]+)"/g))els.set('#'+m[1],no());},
 document:{body:{classList:{add(){}}},createElement:no,createTextNode:text=>{const n=no('#text');n.textContent=text;return n},querySelectorAll:()=>[]},window:{confirm:()=>true},Date,URLSearchParams,AbortSignal, Blob, File: class File extends Blob {constructor(parts,name,op){super(parts,op);this.name=name;}}, requestAnimationFrame:f=>f(), navigator:{clipboard:{writeText:async()=>{}}},
 setTimeout:f=>{timers.add(f);return f},clearTimeout:f=>timers.delete(f),
 createImageBitmap:async()=>({...dimensao,close(){}}),
 api:async (rota,dados,metodo)=>{assert.equal(dados,undefined);assert.equal(metodo,undefined);if(rota==='clientes'){consultasHttp.push(rota);return clientesConsulta;}if(Object.hasOwn(dadosConsulta,rota)){consultasHttp.push(rota);return dadosConsulta[rota];}assert.equal(rota,'autenticacao/csrf');return {token:'csrf-ficticio'}},
 fetch:async (rota,op)=>{
   if(rota==='/api/assistente/consumo'){leituras++;assert.equal(op.method,'GET');return {ok:true,json:async()=>dadosCota}}
   assert.equal(op.headers['X-CSRF-TOKEN'],'csrf-ficticio');
   chamadas.push({rota,metodo:op.method,corpo:op.body?(op.headers['Content-Type']==='application/json'?JSON.parse(op.body):op.body):undefined});
   const r=respostas.shift();assert(r,'Requisição inesperada '+rota);
   if(r.falha)throw Error('rede');
   return {status:r.status??200,ok:(r.status??200)<400,json:async()=>r.data};
 },main:{replaceChildren(s){assert.equal(s,secao)}},hoje:()=> '2026-12-30',abrir:(tela,periodo)=>{if(vm.runInContext('!!pausarAssistente',ctx)){if(tela==='assistente')return; if(!vm.runInContext('pausarAssistente()',ctx))return;}navegacoes.push({tela,periodo});if(tela==='assistente')vm.runInContext('mostrarAssistente()',ctx)},login:msg=>{throw Error('LOGIN '+msg)},sessao:{usuario:'lucas'},offline:false});
vm.runInContext("let liberarAssistente=null,retornoAssistente=null,pausarAssistente=null,enviando=false;const auth='autenticacao/';\n"+code.slice(code.indexOf('const simonLimiteTextoOcr')),ctx);
const id='aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',int='bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb';
const previa={tipo:'previa',previaId:id,expiraEm:new Date(Date.now()+300000).toISOString(),somenteRevisao:true,precisaAutorizar:true,textoParaEnviar:'Quero 2 Demoágua.\nAqui é [CLIENTE_01].',dadosLocais:[{identificador:'[CLIENTE_01]',valorOriginal:'Fictício <script>'}]};
const interpretacao={tipo:'pedido',interpretacaoId:int,somenteRevisao:true,expiraEm:new Date(Date.now()+1800000).toISOString(),pedido:{intencao:'registrar_venda',cliente:'Fictício',itens:[{produto:'Demoágua',quantidade:2,tipoVenda:'troca'}],formaPagamento:'pix',situacaoPagamento:'prometido',informacoesFaltantes:['Confirme cliente']},vaziosDeclarados:0,emprestimoPrevisto:2};
const abrirPedido=(interpretacao,pedido=interpretacao.pedido)=>({rascunhoId:interpretacao.interpretacaoId,versao:1,pedido,busca:{candidatos:[]},rascunho:{cliente:null,itens:[],entrega:null},revisao:{itens:[],pendencias:[],total:null},somenteRevisao:true});
const e=id=>els.get('#'+id), tudo=(n)=>[n,...n.children.flatMap(tudo)], botao=(txt)=>tudo(e('simonConversa')).find(n=>n.tag==='button'&&n.textContent===txt&&!n.disabled);
const enviar=async txt=>{e('simonTexto').value=txt;e('simonTexto').oninput();await e('assistenteForm').submit({preventDefault(){},stopPropagation(){}})};
(async()=>{
 vm.runInContext('mostrarAssistente()',ctx);
 respostas.push({data:previa});await enviar('Quero 2 Demoágua de troca.\nAqui é Fictício.');
 assert.equal(chamadas.length,1);
 assert.equal(chamadas[0].rota,'/api/assistente/contexto/previas');
 assert.deepEqual(chamadas[0].corpo,{texto:'Quero 2 Demoágua de troca.\nAqui é Fictício.',historico:[],imagem:false});
 assert(tudo(e('simonConversa')).some(n=>n.textContent===previa.textoParaEnviar));
 assert(tudo(e('simonConversa')).some(n=>n.textContent.includes('Fictício <script>')));
 assert(e('simonTexto').disabled);
 const autorizar=botao('Autorizar interpretação');
 respostas.push({data:interpretacao},{data:abrirPedido(interpretacao)});
 await Promise.all([autorizar.onclick(),autorizar.onclick()]);
 assert.equal(chamadas.length,3);
 assert.deepEqual(chamadas[1],{rota:'/api/assistente/contexto/previas/'+id+'/interpretar',metodo:'POST',corpo:{autorizado:true}});
 assert.equal(chamadas[2].rota,'/api/assistente/rascunhos');
 assert(tudo(e('simonConversa')).some(n=>n['aria-label']==='Buscar nome'&&n.value==='Fictício'));
 assert(!botao('Aplicar dados'));assert(!botao('Revisar venda'));
 respostas.push({status:204});await botao('Cancelar pedido').onclick();
 assert.equal(chamadas[3].rota,'/api/assistente/rascunhos/'+int+'?versao=1');
 assert(!e('simonTexto').disabled);
 respostas.push({data:previa});await enviar('Quero 2 Demoágua.');
 respostas.push({status:204});await botao('Editar mensagem').onclick();
 assert.equal(chamadas[5].metodo,'DELETE');assert.equal(e('simonTexto').value,'Quero 2 Demoágua.');
 respostas.push({status:422,data:{mensagem:'Texto não suportado.'}});await enviar('pergunta livre');
 assert.equal(e('simonTexto').value,'pergunta livre');assert(!botao('Autorizar interpretação'));
 respostas.push({data:previa});await enviar('Quero 2 Demoágua.');
 respostas.push({falha:true});await botao('Autorizar interpretação').onclick();
 assert(!botao('Autorizar interpretação'));assert.equal(e('simonTexto').value,'Quero 2 Demoágua.');
 assert.equal(chamadas.filter(c=>c.rota.endsWith('/interpretar')).length,2);
 const antes=chamadas.length;
 const arquivo={name:'print.png',type:'image/png',size:10};
 const ocr={textoOriginal:'Hoje\nManda duas Demoágua',textoLimpo:'Manda duas Demoágua',textoProtegido:'Manda duas Demoágua',dadosIdentificados:[],requerRevisao:true,envioAutorizado:false,requisicoesGemini:0};
 e('simonArquivo').files=[arquivo];await e('simonArquivo').onchange();
 respostas.push({data:ocr});
 await enviar('Legenda separada');
 assert.equal(chamadas.length,antes+1);
 assert.equal(chamadas.at(-1).rota,'/api/assistente/imagens/extrair');
 assert.equal(chamadas.at(-1).corpo,arquivo);
 assert(!botao('Autorizar interpretação'));
 let editor=tudo(e('simonConversa')).find(n=>n.tag==='textarea'&&!n.disabled);
 assert.equal(editor.value,ocr.textoOriginal);
 editor.value='x'.repeat(14001);editor.oninput();
 assert(!botao('Preparar prévia'));
 editor.value='Quero 3 Demoágua de troca.';editor.oninput();
 respostas.push({status:422,data:{mensagem:'Corrija o pedido.'}});
 await botao('Preparar prévia').onclick();
 assert.equal(editor.value,'Quero 3 Demoágua de troca.');assert(!editor.disabled);
 respostas.push({data:previa});
 await botao('Preparar prévia').onclick();
 assert.equal(chamadas.at(-1).rota,'/api/assistente/contexto/previas');
 assert.deepEqual(chamadas.at(-1).corpo,{texto:'Quero 3 Demoágua de troca.',historico:[],imagem:true});
 assert(editor.disabled);assert(botao('Autorizar interpretação'));
 respostas.push({status:204});await botao('Descartar').onclick();
 const chamadasAntes=chamadas.length;
 e('simonArquivo').files=[arquivo];await e('simonArquivo').onchange();
 respostas.push({data:ocr});await enviar('');
 await botao('Descartar').onclick();
 assert.equal(chamadas.length,chamadasAntes+1); // descarte do OCR não faz HTTP
 e('simonArquivo').files=[arquivo];await e('simonArquivo').onchange();
 respostas.push({status:422,data:{mensagem:'Imagem inválida.'}});await enviar('');
 assert(!botao('Preparar prévia'));assert(!e('simonTexto').disabled);
 respostas.push({data:{...previa,expiraEm:new Date(Date.now()-1000).toISOString()}});await enviar('Quero 2 Demoágua.');
 assert(!botao('Autorizar interpretação'));
 respostas.push({status:404,data:{mensagem:'Expirada'}});await botao('Descartar').onclick();
 assert(!e('simonTexto').disabled);
 const antesCrop=chamadas.length;
 const arquivoCrop={name:'print-inteiro.png',type:'image/png',size:100};
 e('simonArquivo').files=[arquivoCrop];await e('simonArquivo').onchange();
 await e('simonRecortar').onclick();
 assert(e('simonDialogRecorte').open);assert(e('simonEnviar').disabled);
 const canvas=e('simonCanvasRecorte');
 const ponteiro=(x,y)=>({clientX:x,clientY:y,pointerType:'mouse',button:0,pointerId:1,preventDefault(){}});
 canvas.onpointerdown(ponteiro(5,10));canvas.onpointermove(ponteiro(95,100));canvas.onpointerup(ponteiro(95,100));
 await e('simonAplicarRecorte').onclick();
 assert(!e('simonDialogRecorte').open,e('simonRecorteStatus').textContent);
 assert.match(e('simonNomeArquivo').textContent,/Recorte-print-inteiro/);
 assert.equal(chamadas.length,antesCrop);
 await e('simonRecortar').onclick();
 e('simonCancelarRecorte').onclick();
 assert.match(e('simonNomeArquivo').textContent,/Recorte-print-inteiro/);
 await e('simonRecortar').onclick();
 e('simonRecorteInteiro').onclick();await e('simonAplicarRecorte').onclick();
 assert.equal(e('simonNomeArquivo').textContent,'print-inteiro.png');
 await e('simonRecortar').onclick();
 // Teste da seleção acessível pelas bordas ajustáveis.
 const limite=e('simonRecorteBase');limite.value=50;limite.oninput();
 await e('simonAplicarRecorte').onclick();
 const chamadaAntes=chamadas.length;
 respostas.push({data:ocr});await enviar('');
 assert.equal(chamadas.length,chamadaAntes+1);
 const enviada=chamadas.at(-1);
 assert.equal(enviada.rota,'/api/assistente/imagens/extrair');
 assert.notEqual(enviada.corpo,arquivoCrop);
 assert.match(enviada.corpo.name,/^Recorte-print-inteiro/);
 assert.equal(enviada.corpo.type,'image/png');
 await botao('Descartar').onclick();
 const geom=vm.runInContext('simonAreaRecorte',ctx);
 assert.equal(geom({x1:.5,y1:.5,x2:.51,y2:.51},100,200),null);
 assert.equal(geom({x1:.7,y1:.1,x2:.2,y2:.5},100,200),null);
 assert.deepEqual(JSON.parse(JSON.stringify(geom({x1:-1,y1:0,x2:2,y2:.5},100,200))),{x:0,y:0,w:100,h:100});
 const antesConversa=chamadas.length;
 respostas.push({data:{tipo:'conversa',resposta:'Olá!',local:true,somenteRevisao:true}});
 await enviar('Oi');assert.equal(chamadas.length,antesConversa+1);assert(!botao('Autorizar interpretação'));
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='Olá!'));
 assert(tudo(e('simonConversa')).some(n=>n.tag==='img'&&n.src==='/simon-mascote.webp'));
 respostas.push({data:previa});await enviar('Como funciona o fiado?');
 assert.deepEqual(chamadas.at(-1).corpo,{texto:'Como funciona o fiado?',historico:[],imagem:false});
 respostas.push({data:{tipo:'conversa',resposta:'Use A receber, Mais > Estoque e compras > Nova compra. <img src=x onerror=alert(1)> https://exemplo.invalid.',somenteRevisao:true}});
 await botao('Autorizar interpretação').onclick();assert(!e('simonTexto').disabled);
 assert(tudo(e('simonConversa')).some(n=>n.textContent.includes('<img src=x onerror=alert(1)>')));
 const botoesLink=tudo(e('simonConversa')).filter(n=>n.className==='simon-link-tela');
 assert.deepEqual(botoesLink.map(n=>n.textContent),['A receber','Mais','Estoque e compras','Nova compra']);
 assert.equal(tudo(e('simonConversa')).filter(n=>n.tag==='img'&&n.src==='/simon-mascote.webp').length,2); // respostas locais recentes, pedido antigo removido
 const antesAtalho=chamadas.length;
 botoesLink[3].onclick();
 assert.deepEqual(navegacoes.at(-1),{tela:'novaCompra',periodo:undefined});
 assert.equal(chamadas.length,antesAtalho);
 ctx.abrir('assistente');
 assert(tudo(e('simonConversa')).some(n=>n.className==='simon-link-tela'&&n.textContent==='Nova compra'));

 respostas.push({data:previa});await enviar('E como quito?');
 assert.deepEqual(chamadas.at(-1).corpo,{texto:'E como quito?',historico:['Como funciona o fiado?'],imagem:false});
 assert(botoesLink[3].disabled);
 const antesBloqueado=navegacoes.length;
 botoesLink[3].onclick();assert.equal(navegacoes.length,antesBloqueado);

 respostas.push({data:{tipo:'esclarecer',resposta:'Você quer registrar ou consultar?',somenteRevisao:true}});
 await botao('Autorizar interpretação').onclick();
 assert(!e('simonTexto').disabled);
 respostas.push({data:previa});await enviar('Registrar');
 assert.deepEqual(chamadas.at(-1).corpo.historico,['Como funciona o fiado?','E como quito?']);
 respostas.push({status:204});await botao('Sem contexto anterior').onclick();
 respostas.push({data:previa});await enviar('Registrar');
 assert.deepEqual(chamadas.at(-1).corpo.historico,[]);
 respostas.push({data:interpretacao},{data:abrirPedido(interpretacao)});await botao('Autorizar interpretação').onclick();
 respostas.push({status:204});await botao('Cancelar pedido').onclick();
 respostas.push({data:previa});await enviar('Outro pedido');
 assert.deepEqual(chamadas.at(-1).corpo.historico,[]);
 respostas.push({status:204});await botao('Descartar').onclick();
 assert.equal(respostas.length,0);
 const trechos=vm.runInContext('simonTrechosNavegacao',ctx);
 assert.deepEqual(JSON.parse(JSON.stringify(trechos('Financeiro > Extrato geral; clientes; não financeiroX; https://evil.invalid'))).filter(t=>t.destino).map(t=>t.destino),[['financeiro'],['extrato']]);
 const linkFinal=tudo(e('simonConversa')).find(n=>n.className==='simon-link-tela'&&n.textContent==='Nova compra');
 linkFinal.onclick();
 assert(vm.runInContext('retornoAssistente !== null',ctx));
 vm.runInContext('descartarRetornoAssistente()',ctx);
 assert.equal(vm.runInContext('retornoAssistente',ctx),null);
 assert.equal(tudo(e('simonConversa')).filter(n=>n.className==='simon-link-tela').length,0);

 assert(!chamadas.some(c=>c.rota.includes('/vendas/registrar')||c.rota.includes('/clientes/cadastrar')));
 // Novo ciclo após limpar; cota vem do servidor, navegação não consome Gemini.
 vm.runInContext('mostrarAssistente()',ctx);
 await new Promise(r=>setImmediate(r));
 assert.equal(e('simonCotaTexto').textContent,'44/450 · 406 restantes');
 assert.equal(e('simonCotaBarra').value,44);
 const antesLongo=chamadas.length;
 for(let i=1;i<=54;i++){
   respostas.push({data:{tipo:'conversa',resposta:'Resposta '+i,local:true,somenteRevisao:true}});
   await enviar('Pergunta '+i);
 }
 assert.equal(chamadas.length,antesLongo+54);
 const usuarios=tudo(e('simonConversa')).filter(n=>n.className==='simon-mensagem simon-usuario');
 assert.equal(usuarios.length,8);
 assert(usuarios[0].textContent.includes('Pergunta 47'));
 assert(usuarios.at(-1).textContent.includes('Pergunta 54'));
 assert.equal(tudo(e('simonConversa')).filter(n=>n.tag==='img'&&n.src==='/simon-mascote.webp').length,8);
 // Troca de aba normal preserva toda a conversa, inclusive prévia.
 respostas.push({data:previa});await enviar('Pedido ainda em revisão');
 assert(botao('Autorizar interpretação'));
 ctx.abrir('financeiro');assert(vm.runInContext('retornoAssistente!==null',ctx));
 ctx.abrir('clientes');ctx.abrir('assistente');
 assert(botao('Autorizar interpretação'));
 assert(tudo(e('simonConversa')).filter(n=>n.className==='simon-mensagem simon-usuario').length===8);
 dadosCota={requisicoesHoje:450,requisicoesRestantesHoje:0,limiteRequisicoesPorDia:450};
 respostas.push({data:{tipo:'conversa',resposta:'Resposta final',somenteRevisao:true}});
 await botao('Autorizar interpretação').onclick();
 await new Promise(r=>setImmediate(r));
 assert.equal(e('simonCotaBarra').value,450);
 assert.equal(e('simonCotaBarra').className,'simon-cota-esgotada');
 assert.equal(e('simonCotaTexto').textContent,'450/450 · 0 restantes');
 assert(leituras>0);
 assert.equal(respostas.length,0);
 // Pedido incompleto avança diretamente ao cliente e ao formulário comercial.
 respostas.push({data:previa});await enviar('Quero 12 galões de água para entrega.');
 const parcial={...interpretacao,pedido:{intencao:'registrar_venda',itens:[{produto:null,quantidade:12,tipoVenda:null}],modalidadeRecebimento:'entrega'}};
 const baseParcial={...abrirPedido(parcial),busca:{candidatos:[{id:2,nome:'João Teste',ativo:true}]},
   rascunho:{cliente:null,itens:[{quantidade:12}],entrega:true}};
 respostas.push({data:parcial},{data:baseParcial});await botao('Autorizar interpretação').onclick();
 assert(!botao('Aplicar dados'));assert(botao('Selecionar João Teste'));
 respostas.push({data:{...baseParcial,versao:2,rascunho:{...baseParcial.rascunho,cliente:{id:2,nome:'João Teste'}}}},
   {data:[{id:1,nome:'Demoágua',precoTroca:6,precoCompleto:26}]});
 await botao('Selecionar João Teste').onclick();
 const campo=nome=>tudo(e('simonConversa')).find(n=>['input','select'].includes(n.tag)&&n['aria-label']===nome&&!n.disabled);
 assert.equal(campo('Quantidade 1').value,'12');
 assert.equal(campo('Produto 1').value,'');
 assert.equal(campo('Recebimento').value,'entrega');
 assert.equal(campo('Vazios recebidos 1').value,'');
 assert(!chamadas.some(c=>c.rota.includes('/contexto/pedidos/')));
 respostas.push({status:204});await botao('Cancelar pedido').onclick();
 assert.equal(chamadas.at(-1).rota,'/api/assistente/rascunhos/'+int+'?versao=2');
 assert.equal(respostas.length,0);
 // Abertura perdida: recupera o mesmo ID, sem chamar o Gemini outra vez.
 respostas.push({data:previa});await enviar('Quero 2 águas.');
 respostas.push({data:parcial},{falha:true},{status:404,data:{mensagem:'Não encontrado'}});
 await botao('Autorizar interpretação').onclick();
 assert(botao('Retomar revisão comercial'));
 respostas.push({data:baseParcial});await botao('Retomar revisão comercial').onclick();
 assert(botao('Selecionar João Teste'));
 respostas.push({status:204});await botao('Cancelar pedido').onclick();
 // Captura longa: OCR sequencial, ordem preservada, somente uma prévia.
 const faixas=vm.runInContext('simonFaixasImagem',ctx);
 const geometria=faixas(1080,6200,7*1024*1024);
 assert.equal(geometria.length,3);
 assert.equal(geometria[0].y,0);
 assert.equal(geometria.at(-1).y+geometria.at(-1).h,6200);
 assert.equal(geometria[1].y,geometria[0].h-120);
 assert.throws(()=>faixas(3500,12000,15000000),/Print muito longo/);
 dimensao={width:1080,height:6200};
 const longo={name:'conversa-longa.png',type:'image/png',size:7*1024*1024};
 const partes=['Ontem\nQuero 2 Testeágua.\nJá entreguei.','Hoje\nBom dia, tudo bem?\nQuero 5 Demoágua.','Melhor 4 Demoágua.\nVou pagar no Pix amanhã.\nObrigado!'];
 e('simonArquivo').files=[longo];await e('simonArquivo').onchange();
 const antesFaixas=chamadas.length;
 for (const t of partes) respostas.push({data:{...ocr,textoOriginal:t,textoLimpo:t}});
 await enviar('');
 assert.equal(chamadas.length,antesFaixas+3);
 assert(chamadas.slice(antesFaixas).every(x=>x.rota.endsWith('/imagens/extrair')));
 let editorLongo=tudo(e('simonConversa')).find(n=>n.tag==='textarea'&&!n.disabled);
 assert(editorLongo.value.indexOf('Ontem')<editorLongo.value.indexOf('Hoje'));
 assert(editorLongo.value.includes('Melhor 4 Demoágua'));
 assert(!botao('Autorizar interpretação'));
 editorLongo.value+='\n'+'conversa aleatória '.repeat(260);
 editorLongo.oninput();assert(botao('Preparar prévia'));
 respostas.push({data:previa});await botao('Preparar prévia').onclick();
 assert.equal(chamadas.at(-1).corpo.imagem,true);
 assert.equal(chamadas.at(-1).corpo.historico.length,0);
 assert(chamadas.at(-1).corpo.texto.length>4000);
 respostas.push({falha:true});await botao('Autorizar interpretação').onclick();
 assert(e('simonTexto').value.length>4000);
 respostas.push({data:previa});await enviar(e('simonTexto').value);
 assert.equal(chamadas.at(-1).corpo.imagem,true);
 respostas.push({status:204});await botao('Descartar').onclick();
 // Erro na segunda faixa: não gera uma prévia incompleta.
 e('simonArquivo').files=[longo];await e('simonArquivo').onchange();
 respostas.push({data:ocr},{status:429,data:{mensagem:'Aguarde.'}});
 await enviar('');
 assert(!botao('Preparar prévia'));
 assert(!botao('Autorizar interpretação'));
 assert.equal(respostas.length,0);
 // Venda real: integração contratual simulada, preservação da confirmação após falha.
 respostas.push({data:previa});await enviar('Quero 2 Demoágua de troca. Aqui é João Teste.');
 const vendaRascunho=int;
 const pedido={...interpretacao.pedido,cliente:'João Teste',modalidadeRecebimento:'entrega',endereco:'Rua Teste, 10',previsaoPagamento:'amanhã'};
 const atualizado={...interpretacao,interpretacaoId:vendaRascunho,pedido};
 const clienteReal={id:2,nome:'João Teste',endereco:'Rua Teste, 10'};
 const rascunho={cliente:null,itens:[{produtoId:1,quantidade:2,modalidade:1}],entrega:true,endereco:'Rua Teste, 10',recebimentoConfirmado:false};
 const base={vaziosDeclarados:2,rascunhoId:vendaRascunho,versao:1,pedido,busca:{candidatos:[{id:2,nome:'João Teste',ativo:true,telefoneMascarado:'••'}]},rascunho,revisao:{itens:[],pendencias:[],total:null},somenteRevisao:true};
 respostas.push({data:atualizado},{data:base});
 await botao('Autorizar interpretação').onclick();
 assert.equal(chamadas.at(-1).rota,'/api/assistente/rascunhos');
 assert.equal(chamadas.at(-1).corpo.interpretacaoId,vendaRascunho);
 const confirmado={...rascunho,cliente:clienteReal};
 respostas.push({data:{...base,versao:2,rascunho:confirmado}},{data:[{id:1,nome:'Demoágua',precoTroca:6,precoCompleto:26}]});
 await botao('Selecionar João Teste').onclick();
 const campoVenda=rotulo=>tudo(e('simonConversa')).find(n=>n['aria-label']===rotulo&&!n.disabled);
 assert.equal(campoVenda('Vazios recebidos 1').value,'2');
 campoVenda('Quantidade 1').value='3';campoVenda('Quantidade 1').oninput();
 assert.equal(campoVenda('Vazios recebidos 1').value,'3');
 campoVenda('Vazios recebidos 1').value='1';campoVenda('Vazios recebidos 1').oninput();
 campoVenda('Quantidade 1').value='2';campoVenda('Quantidade 1').oninput();
 assert.equal(campoVenda('Vazios recebidos 1').value,'1');
 campoVenda('Vazios recebidos 1').value='';campoVenda('Vazios recebidos 1').oninput();
 const formaVenda=campoVenda('Forma real');formaVenda.value='1';formaVenda.onchange();
 assert.equal(campoVenda('Valor recebido (R$)').value,'12.00');
 campoVenda('Quantidade 1').value='3';campoVenda('Quantidade 1').oninput();
 assert.equal(campoVenda('Valor recebido (R$)').value,'18.00');
 campoVenda('Valor recebido (R$)').value='10';campoVenda('Valor recebido (R$)').oninput();
 campoVenda('Quantidade 1').value='2';campoVenda('Quantidade 1').oninput();
 assert.equal(campoVenda('Valor recebido (R$)').value,'10');
 formaVenda.value='4';formaVenda.onchange();
 campoVenda('Recebimento').value='retirada';campoVenda('Recebimento').onchange();
 assert(campoVenda('Endereço de entrega').parent.hidden);
 campoVenda('Recebimento').value='entrega';campoVenda('Recebimento').onchange();
 assert.equal(campoVenda('Forma real').value,'4');
 const antesVal=chamadas.length;
 await botao('Calcular e revisar').onclick();
 assert.equal(chamadas.length,antesVal);
 campoVenda('Vazios recebidos 1').value='1';
 const rev3={...base,versao:3,rascunho:{...confirmado,recebimentoConfirmado:true,vaziosDevolvidos:1,pagamento:4,vencimento:'2026-12-31'},revisao:{itens:[{produto:'Demoágua',quantidade:2,modalidade:1,precoUnitario:6,subtotal:12}],total:12,emprestimosEstimados:{1:1},pendencias:['Item 1: confirme produto, modalidade, quantidade e preço atual.'],revisaoCompleta:false}};
 respostas.push({data:rev3});await botao('Calcular e revisar').onclick();
 assert.equal(chamadas.at(-1).metodo,'PUT');
 assert.equal(chamadas.at(-1).corpo.vaziosDevolvidos,1);
 assert.equal(chamadas.at(-1).corpo.valorRecebidoConfirmado,null);
 assert.equal(chamadas.at(-1).corpo.pagamento,4);
 assert.equal(chamadas.at(-1).corpo.itens[0].precoExibidoConfirmado,undefined);
 const rotuloFinal='Confirmar venda • '+(12).toLocaleString('pt-BR',{style:'currency',currency:'BRL'});
 assert(botao(rotuloFinal));
 const rev4={...rev3,versao:4,rascunho:{...rev3.rascunho,itens:[{...rev3.rascunho.itens[0],precoConfirmado:6}]},revisao:{...rev3.revisao,pendencias:[],revisaoCompleta:true}};
 const final=botao(rotuloFinal);const antesFinal=chamadas.length;
 respostas.push({data:rev4},{falha:true});await Promise.all([final.onclick(),final.onclick()]);
 assert.equal(chamadas.length,antesFinal+2);
 assert.equal(chamadas.at(-2).corpo.itens[0].precoExibidoConfirmado,6);
 assert.deepEqual(chamadas.at(-1).corpo,{rascunhoId:vendaRascunho,versao:4,confirmado:true});
 assert.equal(chamadas.at(-1).rota,'/api/assistente/vendas/registrar');
 assert.equal([...storage.values()][0],vendaRascunho);
 assert(!botao(rotuloFinal));assert(botao('Consultar confirmação'));
 respostas.push({status:404,data:{mensagem:'Não encontrada'}});await botao('Consultar confirmação').onclick();
 assert.equal([...storage.values()][0],vendaRascunho);
 respostas.push({data:{rascunhoId:vendaRascunho,idSincronizacao:vendaRascunho,vendaId:23,finalizado:true,situacao:'ja_registrada',venda:{id:23,valorTotal:12}}});
 await botao('Consultar confirmação').onclick();
 assert.equal(storage.size,0);assert(tudo(e('simonConversa')).some(n=>n.textContent==='✓ Venda registrada'));
 assert.equal(chamadas.filter(c=>c.rota.endsWith('/vendas/registrar')).length,1);
 assert.equal(respostas.length,0);
 // Quitação: busca e seleção reais, valor integral, declaração e confirmação.
 const iniciarOperacao=async (tipo,pedido)=>{
   respostas.push({data:previa});await enviar(tipo==='quitacao'?'João Teste pagou o Pix.':'João Teste devolveu um garrafão.');
   respostas.push({data:{tipo,pedido,somenteRevisao:true}});if(pedido.cliente||pedido.telefone)respostas.push({data:buscaOp});await botao('Autorizar interpretação').onclick();
 };
 const clienteOp={id:2,nome:'João Teste'};
 const buscaOp={candidatos:[{...clienteOp,ativo:true,telefoneMascarado:'••00'}]};
 const selecionarClienteOp=async (dados)=>{
   assert.equal(campoVenda('Buscar nome').value,'João Teste');
   respostas.push({data:{cliente:clienteOp,somenteConsulta:true,...dados}});await botao('Selecionar João Teste').onclick();
 };
 const qid='eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee';
 await iniciarOperacao('quitacao',{intencao:'informar_pagamento',cliente:'João Teste',valorPagamentoInformado:12,formaPagamento:'pix'});
 await selecionarClienteOp({contas:[{id:8,vendaId:23,saldoPendente:12,tipoPendencia:'PixPendente'}]});
 assert(!botao('Selecionar conta #8'));
 assert.equal(campoVenda('Valor realmente recebido (R$)').value,'12');
 assert.equal(campoVenda('Forma de pagamento').value,'2');
 const antesQuit=chamadas.length;
 campoVenda('Valor realmente recebido (R$)').value='12';
 campoVenda('Forma de pagamento').value='2';
 await botao('Revisar quitação').onclick();
 assert.equal(chamadas.length,antesQuit); // sem declaração
 campoVenda('Confirmo o recebimento integral').checked=true;
 campoVenda('Valor realmente recebido (R$)').value='11';
 await botao('Revisar quitação').onclick();
 assert.equal(chamadas.length,antesQuit); // valor parcial
 campoVenda('Valor realmente recebido (R$)').value='12';
 const qrev={quitacaoId:qid,versao:1,expiraEm:new Date(Date.now()+300000).toISOString(),clienteId:2,nomeCliente:'João Teste',contaId:8,vendaId:23,valor:12,formaPagamento:'Pix',precisaConfirmar:true,somenteRevisao:true};
 respostas.push({data:qrev});await botao('Revisar quitação').onclick();
 assert.equal(chamadas.at(-1).rota,'/api/assistente/quitacoes/revisar');
 assert.deepEqual(chamadas.at(-1).corpo,{nome:'João Teste',telefone:null,clienteId:2,clienteConfirmado:true,contaId:8,valorRecebido:12,formaPagamento:2,recebido:true});
 const qfinal=botao('Confirmar quitação');
 const qresp={quitacaoId:qid,idSincronizacao:qid,pagamentoId:19,situacao:'registrada',finalizado:true,pagamento:{id:19,idSincronizacao:qid,valor:12,vendaId:23}};
 respostas.push({data:qresp});await Promise.all([qfinal.onclick(),qfinal.onclick()]);
 assert.equal(chamadas.at(-1).rota,'/api/assistente/quitacoes/registrar');
 assert.deepEqual(chamadas.at(-1).corpo,{quitacaoId:qid,versao:1,confirmado:true});
 assert.equal(chamadas.filter(c=>c.rota.endsWith('/quitacoes/registrar')).length,1);
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='✓ Quitação registrada'));
 assert.equal(storage.size,0);
 // Devolução: seleção do empréstimo/marca, rejeita quantidade acima do saldo.
 const did='ffffffff-ffff-ffff-ffff-ffffffffffff';
 await iniciarOperacao('devolucao',{intencao:'devolver_garrafao',cliente:'João Teste',quantidadeDevolucao:1,marcaDevolucao:'Demoágua'});
 await selecionarClienteOp({emprestimos:[{id:5,produtoId:1,nomeProduto:'Demoágua',saldo:2}]});
 assert(!botao('Selecionar empréstimo #5'));
 assert.equal(campoVenda('Quantidade recebida').value,'1');
 const antesDev=chamadas.length;
 campoVenda('Quantidade recebida').value='3';
 campoVenda('Confirmo a marca e o recebimento físico').checked=true;
 await botao('Revisar devolução').onclick();assert.equal(chamadas.length,antesDev);
 campoVenda('Quantidade recebida').value='1';
 const drev={devolucaoId:did,versao:1,expiraEm:new Date(Date.now()+300000).toISOString(),clienteId:2,nomeCliente:'João Teste',emprestimoId:5,produtoId:1,nomeProduto:'Demoágua',saldoPendente:2,quantidade:1,saldoPrevisto:1,precisaConfirmar:true,somenteRevisao:true};
 respostas.push({data:drev});await botao('Revisar devolução').onclick();
 assert.equal(chamadas.at(-1).rota,'/api/assistente/devolucoes/revisar');
 assert.deepEqual(chamadas.at(-1).corpo,{nome:'João Teste',telefone:null,clienteId:2,clienteConfirmado:true,emprestimoId:5,produtoId:1,saldoConferido:2,quantidade:1,recebido:true});
 const dfinal=botao('Confirmar devolução');
 respostas.push({falha:true});await Promise.all([dfinal.onclick(),dfinal.onclick()]);
 assert.equal(chamadas.filter(c=>c.rota.endsWith('/devolucoes/registrar')).length,1);
 assert.deepEqual(JSON.parse([...storage.values()][0]),{operacao:'devolucao',id:did});
 respostas.push({status:404,data:{mensagem:'Não localizada'}});await botao('Consultar confirmação').onclick();
 assert.equal(storage.size,1);
 const dresp={devolucaoId:did,idSincronizacao:did,registroDevolucaoId:10,situacao:'ja_registrada',finalizado:true,devolucao:{id:10,idSincronizacao:did,quantidade:1,emprestimoId:5,clienteId:2,produtoId:1}};
 respostas.push({data:dresp});await botao('Consultar confirmação').onclick();
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='✓ Devolução registrada'));
 assert.equal(storage.size,0);assert.equal(respostas.length,0);
 // Lista local: só ativos, escolha explícita e revalidação.
 await iniciarOperacao('quitacao',{intencao:'informar_pagamento'});
 const antesLista=chamadas.length;
 await botao('Ver clientes cadastrados').onclick();
 const seletor=campoVenda('Clientes cadastrados');
 assert(seletor);assert(seletor.children.some(x=>x.value==='2'));assert(!seletor.children.some(x=>x.value==='4'));
 assert.equal(chamadas.length,antesLista);
 seletor.value='2';
 respostas.push({data:buscaOp},{data:{cliente:clienteOp,somenteConsulta:true,contas:[]}});
 await botao('Usar cliente selecionado').onclick();
 assert.equal(chamadas.at(-2).rota,'/api/assistente/quitacoes/clientes/buscar');
 assert.equal(chamadas.at(-1).rota,'/api/assistente/quitacoes/contas');
 assert.equal(chamadas.at(-1).corpo.clienteId,2);
 assert(!botao('Confirmar quitação'));
 await botao('Cancelar operação').onclick();
 // Consultas são somente GET e não passam pelo provedor, nem pelo histórico.
 const antesConsultas=chamadas.length;
 await enviar('Quanto vendi hoje?');
 assert.equal(chamadas.length,antesConsultas);
 assert.equal(consultasHttp.at(-1),'relatorios/diario');
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='Financeiro · hoje'));
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='Indisponível'));
 await enviar('Qual o saldo de hoje?');
 assert.equal(consultasHttp.at(-1),'relatorios/diario');
 await enviar('Quanto vendi esse mês?');
 assert.equal(consultasHttp.at(-1),'relatorios/mensal');
 await enviar('Quem está devendo?');
 assert.equal(consultasHttp.at(-1),'contasreceber');
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='Total pendente'));
 await enviar('Quanto João Teste deve?');
 assert(consultasHttp.includes('clientes/2'));
 assert(consultasHttp.includes('contasreceber?clienteId=2'));
 assert(consultasHttp.includes('emprestimos?clienteId=2'));
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='Situação de João Teste'));
 await enviar('Como está meu estoque?');
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='27 garrafão(ões)'));
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='Sem controle de estoque'));
 await enviar('Quem tem garrafões emprestados?');
 assert.equal(consultasHttp.at(-1),'emprestimos');
 await enviar('Quantas entregas faltam hoje?');
 assert.equal(consultasHttp.at(-1),'entregas');
 await enviar('Última compra do João Teste');
 assert.equal(consultasHttp.at(-1),'vendas?clienteId=2');
 assert.equal(chamadas.length,antesConsultas);
 // A mesma pergunta com homônimos exige escolha, sem ler a ficha errada.
 clientesConsulta.push({id:3,nome:'João Teste',ativo:true});
 const antesAmbig=consultasHttp.length;
 await enviar('Quanto João Teste deve?');
 assert.deepEqual(consultasHttp.slice(antesAmbig),['clientes']);
 const selConsulta=tudo(e('simonConversa')).find(n=>n['aria-label']==='Cliente para consulta'&&!n.disabled);
 assert(selConsulta);assert(selConsulta.children.some(n=>n.value==='3'));
 selConsulta.value='2';await botao('Consultar cliente').onclick();
 assert.equal(consultasHttp.at(-2),'contasreceber?clienteId=2');
 clientesConsulta.pop();
 // Pergunta menos previsível: classificação autorizada pelo Gemini; o resultado
 // real é construído localmente, nunca retornado à IA.
 respostas.push({data:previa});await enviar('Você consegue conferir o movimento financeiro deste dia para mim, Simon?');
 assert.deepEqual(chamadas.at(-1).corpo.historico,[]);
 respostas.push({data:{tipo:'consulta',somenteRevisao:true,consulta:{assunto:'financeiro',periodo:'diario'}}});
 await botao('Autorizar interpretação').onclick();
 assert.equal(consultasHttp.at(-1),'relatorios/diario');
 assert.equal(chamadas.length,antesConsultas+2);
 // Intenção de escrita, exemplo ou pergunta de instrução nunca fica na consulta local.
 for(const texto of ['João Teste pagou 12 reais','Como consultar o estoque?', 'Se eu vender hoje quanto ganho?', 'Registre a quitação do João Teste','João Teste devolveu um garrafão','Quanto vendi ontem e registre outra venda'])
   assert.equal(vm.runInContext('simonConsultaLocal('+JSON.stringify(texto)+')',ctx),null);
 // Despesa: sugestão, categorias reais, confirmação explícita, persistência
 // idempotente e recuperação sem segunda escrita.
 const despesaSug={tipo:'despesa',somenteRevisao:true,despesa:{categoria:'combustivel',descricao:'Gasolina',valor:50.25,data:'ontem'}};
 const iniciarDespesa=async(sug=despesaSug)=>{
   respostas.push({data:previa});await enviar('O abastecimento da moto ficou em 50,25.');
   respostas.push({data:sug});await botao('Autorizar interpretação').onclick();
 };
 await iniciarDespesa();
 assert.equal(campo('Categoria').value,'1');
 assert.equal(campo('Data').value,'2026-12-29');
 assert.equal(campo('Valor (R$)').value,'50.25');
 assert(!campo('Categoria').children.some(c=>c.value==='2'||c.value==='3'));
 const antesDesp=chamadas.length;
 campo('Valor (R$)').value='-1';await botao('Registrar despesa').onclick();
 assert.equal(chamadas.length,antesDesp);
 campo('Valor (R$)').value='50.25';campo('Data').value='2026-12-31';await botao('Registrar despesa').onclick();
 assert.equal(chamadas.length,antesDesp);
 campo('Data').value='2026-12-29';ctx.window.confirm=()=>false;
 await botao('Registrar despesa').onclick();assert.equal(chamadas.length,antesDesp);
 ctx.window.confirm=()=>true;
 await botao('Cancelar despesa').onclick();assert.equal(chamadas.length,antesDesp);
 await iniciarDespesa({...despesaSug,despesa:{categoria:'Não cadastrada',valor:50.25}});
 assert.equal(campo('Categoria').value,'');campo('Categoria').value='4';
 respostas.push({status:400,data:{mensagem:'Categoria inativa'}});await botao('Registrar despesa').onclick();
 assert.equal(storage.size,0);assert.equal(campo('Categoria').value,'4');assert.equal(campo('Valor (R$)').value,'50.25');
 const confirmarDesp=botao('Registrar despesa');
 respostas.push({falha:true});await Promise.all([confirmarDesp.onclick(),confirmarDesp.onclick()]);
 const pedidoDesp=chamadas.at(-1);
 assert.equal(pedidoDesp.rota,'/api/assistente/despesas/registrar');
 assert.equal(pedidoDesp.corpo.confirmado,true);assert.equal(pedidoDesp.corpo.categoriaDespesaId,4);
 assert.equal(pedidoDesp.corpo.valor,50.25);assert.equal(pedidoDesp.corpo.data,'2026-12-30');
 assert.equal(chamadas.filter(c=>c.rota.endsWith('/despesas/registrar')).length,2);
 assert.deepEqual([...storage.values()],[pedidoDesp.corpo.idSincronizacao]);
 assert(e('simonLimpar').disabled);
 // Abre novamente o assistente com o identificador guardado (sem dados financeiros).
 vm.runInContext('mostrarAssistente()',ctx);
 respostas.push({status:404,data:{mensagem:'Não localizada'}});await botao('Consultar confirmação').onclick();
 assert.equal(storage.size,1);
 const despId=pedidoDesp.corpo.idSincronizacao;
 respostas.push({data:{idSincronizacao:despId,despesaId:9,situacao:'ja_registrada',finalizado:true,despesa:{id:9,idSincronizacao:despId,valor:50.25,nomeCategoria:'Manutenção'}}});
 await botao('Consultar confirmação').onclick();
 assert.equal(storage.size,0);assert(tudo(e('simonConversa')).some(n=>n.textContent==='✓ Despesa registrada'));
 assert.equal(chamadas.filter(c=>c.rota.endsWith('/despesas/registrar')).length,2);
 assert.equal(respostas.length,0);
 // OCR de recibo: só interpreta depois de autorizar, exige data por captura
 // ambígua e registra com a resposta real do servidor.
 e('simonArquivo').files=[arquivo];dimensao={width:100,height:200};await e('simonArquivo').onchange();
 respostas.push({data:{...ocr,textoOriginal:'Comprovante de combustível 50,25',textoLimpo:'Comprovante de combustível 50,25'}});
 await enviar('');assert(!botao('Registrar despesa'));
 respostas.push({data:previa});await botao('Preparar prévia').onclick();
 assert.equal(chamadas.at(-1).corpo.imagem,true);
 respostas.push({data:{...despesaSug,despesa:{...despesaSug.despesa,data:'hoje'}}});
 await botao('Autorizar interpretação').onclick();
 assert.equal(campo('Data').value,'');
 const antesOcrDesp=chamadas.length;
 await botao('Registrar despesa').onclick();assert.equal(chamadas.length,antesOcrDesp);
 campo('Data').value='2026-12-30';
 const rpc=ctx.crypto;
 const comprovanteId='12345678-1234-1234-1234-123456789abc';
 ctx.crypto={randomUUID:()=>comprovanteId};
 respostas.push({data:{idSincronizacao:comprovanteId,despesaId:10,situacao:'registrada',finalizado:true,despesa:{id:10,idSincronizacao:comprovanteId,valor:50.25,nomeCategoria:'Combustível'}}});
 await botao('Registrar despesa').onclick();ctx.crypto=rpc;
 assert.equal(chamadas.at(-1).corpo.idSincronizacao,comprovanteId);
 assert.equal(chamadas.length,antesOcrDesp+1);assert.equal(storage.size,0);
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='Despesa #10 · '+(50.25).toLocaleString('pt-BR',{style:'currency',currency:'BRL'})));
 assert.equal(respostas.length,0);
 // Local: não chama Gemini e usa categorias existentes, sem criar novas.
 dadosConsulta['despesas/categorias'].push({id:5,nome:'Contas do estabelecimento',ativo:true},{id:6,nome:'Outras despesas',ativo:true});
 const nAntes=chamadas.length;
 await enviar('Paguei 150 reais de energia ontem.');
 assert.equal(chamadas.length,nAntes);assert.equal(campo('Categoria').value,'5');assert.equal(campo('Valor (R$)').value,'150');assert.equal(campo('Data').value,'2026-12-29');
 await botao('Cancelar despesa').onclick();
 dadosConsulta['despesas/categorias']=dadosConsulta['despesas/categorias'].filter(c=>c.id!==1);
 await enviar('Gastei 50 reais de gasolina hoje.');
 assert.equal(campo('Categoria').value,'6');assert.equal(chamadas.length,nAntes);await botao('Cancelar despesa').onclick();
 await enviar('Gastei dinheiro com manutenção.');
 assert.equal(campo('Categoria').value,'4');assert.equal(campo('Valor (R$)').value,'');await botao('Registrar despesa').onclick();assert.equal(chamadas.length,nAntes);await botao('Cancelar despesa').onclick();
 for(const t of ['Como faço para registrar uma despesa?','Se eu comprei 2 Demoágua','Gastei 20 reais de gasolina e 10 de energia','João pagou 20 reais de água','Vou comprar 20 Testeágua'])
   assert.equal(vm.runInContext('simonSugestaoLocal('+JSON.stringify(t)+')',ctx),null);
 // Compra local, catálogo ativo, confirmação, falha e recuperação sem repetir POST.
 await enviar('Comprei 20 Testeágua por 3,50 reais cada hoje.');
 assert.equal(chamadas.length,nAntes);assert.equal(campo('Marca').value,'1');assert.equal(campo('Quantidade').value,'20');assert.equal(campo('Custo por unidade (R$)').value,'3.5');
 assert(!campo('Marca').children.some(c=>c.value==='2'));
 campo('Quantidade').value='21';campo('Quantidade').oninput();
 assert(tudo(e('simonConversa')).some(n=>n.textContent===(73.5).toLocaleString('pt-BR',{style:'currency',currency:'BRL'})));
 ctx.window.confirm=()=>false;await botao('Registrar compra').onclick();assert.equal(chamadas.length,nAntes);ctx.window.confirm=()=>true;
 const compraBot=botao('Registrar compra');respostas.push({falha:true});await Promise.all([compraBot.onclick(),compraBot.onclick()]);
 const postCompra=chamadas.at(-1);assert.equal(postCompra.rota,'/api/assistente/compras/registrar');assert.equal(postCompra.corpo.quantidade,21);
 assert.equal(postCompra.corpo.confirmado,true);assert.equal(chamadas.length,nAntes+1);
 vm.runInContext('mostrarAssistente()',ctx);
 const compraId=postCompra.corpo.idSincronizacao;
 respostas.push({status:404,data:{mensagem:'Ainda não localizada'}});await botao('Consultar confirmação').onclick();assert.equal(storage.size,1);
 respostas.push({data:{idSincronizacao:compraId,compraId:44,despesaId:45,situacao:'ja_registrada',finalizado:true,compra:{id:44,idSincronizacao:compraId,tipo:'Entrada',despesaId:45,custoTotal:73.5,quantidade:21,nomeProduto:'Testeágua'}}});
 await botao('Consultar confirmação').onclick();assert.equal(storage.size,0);assert.equal(chamadas.filter(c=>c.rota.endsWith('/compras/registrar')).length,1);
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='✓ Compra registrada'));
 // Compra complexa continua no provedor autorizado, apenas sugestão.
 respostas.push({data:previa});await enviar('A distribuidora recebeu um lote de águas comprado na fábrica.');
 respostas.push({data:{tipo:'compra',somenteRevisao:true,compra:{produto:'Demoágua',quantidade:10,custoUnitario:null,data:'ontem'}}});
 await botao('Autorizar interpretação').onclick();
 assert.equal(campo('Marca').value,'');assert.equal(campo('Custo por unidade (R$)').value,'');
 await botao('Cancelar compra').onclick();assert.equal(respostas.length,0);
 // Marca normalizada (sem substituir por produto sem estoque ou duplicado).
 await enviar('Comprei 20 DEMO-ÁGUA por 3,50 reais cada hoje.');
 assert.equal(campo('Marca').value,'');
 await botao('Cancelar compra').onclick();
 dadosConsulta.produtos[1].controlaEstoque=true;
 await enviar('Comprei 20 DEMO-ÁGUA por 3,50 reais cada hoje.');
 assert.equal(campo('Marca').value,'2');
 await botao('Cancelar compra').onclick();
 dadosConsulta.produtos.push({id:3,nome:'Demo Agua',ativo:true,controlaEstoque:true});
 await enviar('Comprei 20 DEMO-ÁGUA por 3,50 reais cada hoje.');
 assert.equal(campo('Marca').value,'');
 await botao('Cancelar compra').onclick();
 const vd={id:32,clienteId:2,nomeCliente:'João Teste',entrega:true,entregaAcompanhada:true,dataEntrega:null,dataVenda:'2026-12-30T15:00:00Z',valorTotal:12,saldoPendente:12,itens:[{nomeProduto:'Demoágua',quantidade:2,modalidade:'Troca'}]};
 dadosConsulta.entregas=[{venda:vd},{venda:{...vd,id:33,clienteId:4,nomeCliente:'Maria Teste'}},{venda:{...vd,id:34,entregaAcompanhada:false}}];
 dadosConsulta['vendas/32']=vd;
 const antesEntrega=chamadas.length;
 await enviar('Entregas pendentes do João Teste?');
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='Venda #32'));
 assert(!tudo(e('simonConversa')).some(n=>n.textContent==='Venda #33'));
 await enviar('Entreguei as duas águas do João Teste.');
 assert.equal(chamadas.length,antesEntrega);
 assert(botao('Selecionar entrega #32'));assert(!botao('Selecionar entrega #33'));
 await botao('Ver todas as entregas').onclick();
 assert(botao('Selecionar entrega #33'));assert(!botao('Selecionar entrega #34'));
 await botao('Selecionar entrega #32').onclick();
 assert.equal(chamadas.length,antesEntrega);
 ctx.window.confirm=()=>false;await botao('Confirmar entrega').onclick();assert.equal(chamadas.length,antesEntrega);ctx.window.confirm=()=>true;
 const ce=botao('Confirmar entrega');respostas.push({falha:true});await Promise.all([ce.onclick(),ce.onclick()]);
 assert.equal(chamadas.length,antesEntrega+1);
 assert.deepEqual(chamadas.at(-1),{rota:'/api/assistente/entregas/32/confirmar',metodo:'POST',corpo:{clienteId:2,confirmado:true}});
 assert.deepEqual([...storage.values()],['32']);
 vm.runInContext('mostrarAssistente()',ctx);
 await botao('Consultar confirmação').onclick();assert.equal(storage.size,1);
 dadosConsulta['vendas/32']={...vd,dataEntrega:'2026-12-30T18:00:00Z'};
 await botao('Consultar confirmação').onclick();
 assert.equal(storage.size,0);assert.equal(chamadas.length,antesEntrega+1);
 assert(botao('Conferir pagamento desta venda'));
 respostas.push({data:{candidatos:[{id:2,nome:'João Teste',ativo:true}]}},{data:{somenteConsulta:true,cliente:{id:2,nome:'João Teste'},contas:[{id:10,vendaId:32,saldoPendente:12,tipoPendencia:'PixPendente'},{id:11,vendaId:99,saldoPendente:12,tipoPendencia:'PixPendente'}]}});
 await botao('Conferir pagamento desta venda').onclick();
 assert.equal(chamadas.length,antesEntrega+3);
 assert(!botao('Voltar à lista'));
 campo('Valor realmente recebido (R$)').value='12';
 await botao('Revisar quitação').onclick();assert.equal(chamadas.length,antesEntrega+3);
 campo('Confirmo o recebimento integral').checked=true;
 respostas.push({data:{quitacaoId:id,versao:1,somenteRevisao:true,precisaConfirmar:true,clienteId:2,nomeCliente:'João Teste',contaId:10,vendaId:32,valor:12,formaPagamento:'Pix',expiraEm:previa.expiraEm}});
 await botao('Revisar quitação').onclick();
 assert.equal(chamadas.at(-1).corpo.contaId,10);
 assert.equal(chamadas.at(-1).rota,'/api/assistente/quitacoes/revisar');
 assert(botao('Confirmar quitação'));
 assert.equal(chamadas.length,antesEntrega+4);
 assert.equal(respostas.length,0);
 const pagarEntrega=botao('Confirmar quitação');
 respostas.push({data:{quitacaoId:id,idSincronizacao:id,pagamentoId:59,situacao:'registrada',finalizado:true,pagamento:{id:59,idSincronizacao:id,valor:12,vendaId:32}}});
 await Promise.all([pagarEntrega.onclick(),pagarEntrega.onclick()]);
 assert.equal(chamadas.length,antesEntrega+5);
 assert.equal(chamadas.at(-1).rota,'/api/assistente/quitacoes/registrar');
 assert.equal(storage.size,0);
 // Quitação direta, com valor e meio inequívocos, não usa interpretação Gemini.
 respostas.push({data:buscaOp});
 const nLocal=chamadas.length;
 await enviar('João Teste pagou os 12 reais pelo Pix.');
 assert.equal(chamadas.length,nLocal+1);
 assert.equal(chamadas.at(-1).rota,'/api/assistente/quitacoes/clientes/buscar');
 assert.equal(campo('Buscar nome').value,'joao teste');
 await botao('Cancelar operação').onclick();
 assert.equal(respostas.length,0);
 // Variante complexa: interpretação autorizada continua sendo apenas uma sugestão.
 respostas.push({data:previa});await enviar('Pode conferir a entrega que finalizei?');
 respostas.push({data:{tipo:'entrega',somenteRevisao:true,entrega:{cliente:'João Teste'}}});
 await botao('Autorizar interpretação').onclick();
 assert(botao('Selecionar entrega #32'));
 await botao('Cancelar entrega').onclick();
 assert.equal(respostas.length,0);

 // Administração local: nenhuma escrita antes de revisão e confirmação.
 dadosConsulta.produtos=[{id:2,nome:'Demoágua',ativo:true,precoTroca:6,precoCompleto:26,adicionalTransferencia:1}];
 let antesAdmin=chamadas.length;
 await enviar('Quais os preços atuais?');
 assert.equal(chamadas.length,antesAdmin);
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='Preços atuais'));
 await enviar('Altere o preço da Demoágua de troca para 7,50');
 assert.equal(chamadas.length,antesAdmin);
 assert.equal(campo('Produto').value,'2');
 assert.equal(campo('Modalidade').value,'troca');
 assert.equal(campo('Novo valor (R$)').value,'7.50');
 const precosAntes={troca:6,completo:26,adicional:1,transferencia:7};
 const precosDepois={...precosAntes,troca:7.5,transferencia:8.5};
 const revisaoPreco={somenteRevisao:true,produtoId:2,produto:'Demoágua',antes:precosAntes,depois:precosDepois,revisao:'token-precos'};
 respostas.push({data:revisaoPreco});await botao('Revisar reajuste').onclick();
 assert.equal(chamadas.at(-1).rota,'/api/assistente/administracao/precos/revisar');
 assert.deepEqual(chamadas.at(-1).corpo,{produtoId:2,modalidade:'troca',valor:7.5});
 assert.equal(chamadas.length,antesAdmin+1);
 const confPreco=botao('Confirmar reajuste');
 respostas.push({data:{finalizado:true,situacao:'atualizado',produtoId:2,produto:'Demoágua',precos:precosDepois}});
 await Promise.all([confPreco.onclick(),confPreco.onclick()]);
 assert.equal(chamadas.length,antesAdmin+2);
 assert.deepEqual(chamadas.at(-1).corpo,{revisao:'token-precos',confirmado:true});
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='✓ Preço atualizado'));
 antesAdmin=chamadas.length;
 await enviar('Cadastre cliente Lara Demonstração, telefone 88900000009');
 assert.equal(campo('Nome do cliente').value,'Lara Demonstração');
 assert.equal(campo('Telefone com DDD (opcional)').value,'88900000009');
 assert.equal(chamadas.length,antesAdmin);
 const clienteNovo={nome:'Lara Demonstração',telefone:'88900000009',endereco:null,pontoReferencia:null};
 respostas.push({data:{somenteRevisao:true,dados:clienteNovo,pendencias:['Possível duplicidade'],avisos:[],revisaoCompleta:false,revisao:null}});
 await botao('Conferir cadastro').onclick();
 assert(!botao('Confirmar cadastro'));
 await botao('Editar dados').onclick();
 respostas.push({data:{somenteRevisao:true,dados:clienteNovo,pendencias:[],avisos:[],revisaoCompleta:true,revisao:'token-cliente'}});
 await botao('Conferir cadastro').onclick();
 assert.equal(chamadas.length,antesAdmin+2);
 respostas.push({falha:true});await botao('Confirmar cadastro').onclick();
 assert(botao('Tentar a mesma confirmação'));
 respostas.push({data:{finalizado:true,situacao:'ja_cadastrado',cliente:{id:90,nome:clienteNovo.nome}}});
 await botao('Tentar a mesma confirmação').onclick();
 assert.deepEqual(chamadas.at(-1).corpo,{revisao:'token-cliente',confirmado:true});
 assert.equal(chamadas.length,antesAdmin+4);
 assert(tudo(e('simonConversa')).some(n=>n.textContent==='✓ Cliente já cadastrado'));
 antesAdmin=chamadas.length;
 await enviar('Atualize cliente João Teste');
 assert.equal(campo('Cliente a atualizar').value,'2');
 assert.equal(campo('Nome do cliente').value,'João Teste');
 campo('Endereço (opcional)').value='Rua Fictícia';
 const editado={nome:'João Teste',telefone:null,endereco:'Rua Fictícia',pontoReferencia:null};
 respostas.push({data:{somenteRevisao:true,clienteId:2,antes:{...editado,endereco:null},dados:editado,pendencias:[],avisos:[],revisaoCompleta:true,revisao:'token-edicao'}});
 await botao('Conferir cadastro').onclick();
 assert.equal(chamadas.at(-1).rota,'/api/assistente/administracao/clientes-edicao/revisar');
 assert.equal(chamadas.at(-1).corpo.clienteId,2);
 await botao('Cancelar').onclick();
 assert.equal(chamadas.length,antesAdmin+1);
 assert(!botao('Confirmar atualização'));
 assert.equal(respostas.length,0);
 // Gemini: operações administrativas combinadas abrem revisões separadas.
 antesAdmin=chamadas.length;
 respostas.push({data:previa});await enviar('Cadastre cliente Lara Demonstração e aumente todos os preços de troca em 10%');
 assert.equal(chamadas.at(-1).rota,'/api/assistente/contexto/previas');
 respostas.push({data:{tipo:'administracao',somenteRevisao:true,administracao:[
   {acao:'cadastrar_cliente',cliente:'Lara Demonstração'},
   {acao:'reajustar_preco',escopo:'todos',modalidade:'troca',modo:'percentual',valor:10}
 ]}});
 await botao('Autorizar interpretação').onclick();
 assert.equal(chamadas.length,antesAdmin+2);
 respostas.push({data:{somenteRevisao:true,dados:{...clienteNovo,telefone:null},pendencias:[],avisos:[],revisaoCompleta:true,revisao:'token-cliente-combinado'}});
 await botao('Cadastrar cliente · Lara Demonstração').onclick();
 assert.equal(chamadas.at(-1).rota,'/api/assistente/administracao/clientes/revisar');
 assert.equal(chamadas.at(-1).corpo.nome,'Lara Demonstração');
 assert(botao('Confirmar cadastro'));
 assert(!botao('Reajustar preço · Todos os produtos'));
 await botao('Cancelar').onclick();
 const itensLote=[{produtoId:2,produto:'Demoágua',antes:precosAntes,depois:{...precosAntes,troca:6.6,transferencia:7.6}}];
 respostas.push({data:{somenteRevisao:true,itens:itensLote,revisao:'token-lote'}});
 await botao('Reajustar preço · Todos os produtos').onclick();
 assert.equal(chamadas.at(-1).rota,'/api/assistente/administracao/precos-lote/revisar');
 assert.deepEqual(chamadas.at(-1).corpo,{escopo:'todos',produtoId:null,modalidade:'troca',modo:'percentual',valor:10});
 assert.equal(chamadas.length,antesAdmin+4);
 respostas.push({data:{finalizado:true,situacao:'atualizado',itens:itensLote}});
 await botao('Confirmar reajuste').onclick();
 assert.equal(chamadas.at(-1).rota,'/api/assistente/administracao/precos-lote/confirmar');
 assert.equal(chamadas.length,antesAdmin+5);
 assert(!botao('Reajustar preço · Todos os produtos'));
 // Sem nome explícito, a sugestão continua editável, sem chamar a revisão.
 antesAdmin=chamadas.length;
 respostas.push({data:previa});await enviar('Queria incluir uma nova compradora');
 respostas.push({data:{tipo:'administracao',somenteRevisao:true,administracao:[{acao:'cadastrar_cliente',cliente:null}]}});
 await botao('Autorizar interpretação').onclick();
 assert.equal(chamadas.length,antesAdmin+2);
 assert.equal(campo('Nome do cliente').value,'');
 assert(!botao('Confirmar cadastro'));
 await botao('Cancelar').onclick();
 // Cadastro completo: abre diretamente a prévia, mas nunca confirma sozinho.
 antesAdmin=chamadas.length;
 respostas.push({data:previa});await enviar('Gostaria de adicionar uma compradora chamada Larissa Teste 2027');
 const larissa={nome:'Larissa Teste 2027',telefone:null,endereco:'Rua Fictícia, 85',pontoReferencia:null};
 respostas.push({data:{tipo:'administracao',somenteRevisao:true,administracao:[{acao:'cadastrar_cliente',cliente:larissa.nome,endereco:larissa.endereco}]}},
   {data:{somenteRevisao:true,dados:larissa,pendencias:[],avisos:[],revisaoCompleta:true,revisao:'token-larissa'}});
 await botao('Autorizar interpretação').onclick();
 assert.equal(chamadas.length,antesAdmin+3);
 assert.equal(chamadas.at(-1).rota,'/api/assistente/administracao/clientes/revisar');
 assert.deepEqual(chamadas.at(-1).corpo,larissa);
 assert(botao('Confirmar cadastro'));
 await botao('Editar dados').onclick();
 assert.equal(campo('Nome do cliente').value,larissa.nome);
 assert.equal(campo('Endereço (opcional)').value,larissa.endereco);
 await botao('Cancelar').onclick();
 // Edição contextual só antecipa a revisão para um cadastro identificado e uma mudança explícita.
 antesAdmin=chamadas.length;
 respostas.push({data:previa});await enviar('Gostaria de corrigir os dados daquele comprador');
 respostas.push({data:{tipo:'administracao',somenteRevisao:true,administracao:[{acao:'editar_cliente',cliente:'João Teste',endereco:editado.endereco}]}},
   {data:{somenteRevisao:true,clienteId:2,antes:{...editado,endereco:null},dados:editado,pendencias:[],avisos:[],revisaoCompleta:true,revisao:'token-edit-contexto'}});
 await botao('Autorizar interpretação').onclick();
 assert.equal(chamadas.length,antesAdmin+3);
 assert.equal(chamadas.at(-1).rota,'/api/assistente/administracao/clientes-edicao/revisar');
 assert.equal(chamadas.at(-1).corpo.clienteId,2);
 assert(botao('Confirmar atualização'));
 await botao('Cancelar').onclick();
 antesAdmin=chamadas.length;
 respostas.push({data:previa});await enviar('Gostaria de corrigir os dados daquele comprador');
 respostas.push({data:{tipo:'administracao',somenteRevisao:true,administracao:[{acao:'editar_cliente',cliente:'Nome não cadastrado',endereco:editado.endereco}]}});
 await botao('Autorizar interpretação').onclick();
 assert.equal(chamadas.length,antesAdmin+2);
 assert(!botao('Confirmar atualização'));
 await botao('Cancelar').onclick();
 // Falha da prévia automática deixa o formulário disponível para nova revisão.
 antesAdmin=chamadas.length;
 respostas.push({data:previa});await enviar('Gostaria de adicionar outra compradora chamada Beatriz Teste');
 respostas.push({data:{tipo:'administracao',somenteRevisao:true,administracao:[{acao:'cadastrar_cliente',cliente:'Beatriz Teste'}]}},{falha:true});
 await botao('Autorizar interpretação').onclick();
 assert.equal(chamadas.length,antesAdmin+3);
 assert.equal(campo('Nome do cliente').value,'Beatriz Teste');
 assert(botao('Conferir cadastro'));
 assert(!botao('Confirmar cadastro'));
 await botao('Cancelar').onclick();
 assert.equal(respostas.length,0);
 console.log('OK: administração local, preço, cadastro, duplicidade, recuperação de confirmação e edição cancelada.');
 console.log('OK: entrega local, filtro por cliente, confirmação explícita, recuperação sem reenvio e pagamento separado da venda correta.');
 console.log('OK: sugestões de vendas, despesas locais, categorias e compras com confirmação e recuperação.');
 console.log('OK: despesas, categoria real, confirmação explícita, recuperação e ausência de reenvio automático.');
 console.log('OK: consultas reais sem cota, cliente ambíguo, estoque, financeiro, entregas, histórico e classificação sem reenvio dos dados.');
 console.log('OK: lista local de clientes ativos e busca automática.');
 console.log('OK: quitação integral, devolução parcial, validações de recebimento, POST único, recuperação sem reenvio.');
 console.log('OK: cliente real, catálogo, vazios obrigatórios, Pix pendente, preços confirmados, POST único e recuperação de confirmação após falha.');
 console.log('OK: três faixas OCR, sobreposição, datas preservadas, mais de 4000 caracteres, reenvio mantém origem e erro parcial bloqueia a prévia.');
 console.log('OK: regressão da interface e pedido parcial com revisão comercial direta.');
})().catch(e=>{console.error(e);process.exitCode=1});
