# Referência da API

[Instalação e testes](README.md) · Revisão `6577e2a`

Base local `https://localhost:7171`. Use JSON em UTF-8. Nos caminhos, substitua `{id:int}` por um número e `{idVenda:guid}` pela chave de sincronização da venda, sem chaves. Use datas de calendário no formato `YYYY-MM-DD` e instantes ISO 8601 com fuso.

## Sessão no navegador

1. Faça `GET /api/autenticacao/csrf` e guarde o campo `token` em memória. Preserve o cookie da resposta.
2. Faça `POST /api/autenticacao/login` com `usuario` e `senha`. Envie o token no cabeçalho `X-CSRF-TOKEN`. O sucesso retorna 204, sem corpo.
3. Consulte `GET /api/autenticacao/sessao`. Obtenha outro token CSRF com a sessão autenticada. Envie o cabeçalho e os cookies nos pedidos POST, PUT e DELETE.
4. Se `trocaObrigatoria` for verdadeira, apresente a troca de senha antes de carregar dados comerciais. Envie `senhaAtual`, `novaSenha` e `confirmacaoNovaSenha`. Após a troca, faça novo login.
5. Ao sair, envie logout com o token da sessão, descarte o token e impeça o acesso aos dados locais daquela conta.

Prefira servir frontend e API na mesma origem. O navegador administra o cookie HttpOnly. Nunca grave senhas ou tokens na fila offline. Em Development, a descrição OpenAPI fica disponível para usuários autorizados em `/openapi/v1.json`.

## 40 operações dos controllers

| Método | Caminho | Finalidade |
|---|---|---|
| GET | `/api/autenticacao/csrf` | Obter o token CSRF e o cookie associado |
| POST | `/api/autenticacao/login` | Entrar com usuário e senha |
| POST | `/api/autenticacao/alterar-senha` | Trocar a senha e encerrar as sessões da conta |
| GET | `/api/autenticacao/sessao` | Consultar usuário e troca obrigatória |
| POST | `/api/autenticacao/logout` | Encerrar a sessão atual |
| GET | `/api/clientes` | Listar clientes |
| GET | `/api/clientes/{id:int}` | Consultar cliente |
| POST | `/api/clientes` | Cadastrar cliente |
| PUT | `/api/clientes/{id:int}` | Atualizar cliente |
| DELETE | `/api/clientes/{id:int}` | Desativar cliente |
| GET | `/api/contasreceber` | Listar contas a receber |
| GET | `/api/contasreceber/{id:int}` | Consultar conta |
| POST | `/api/contasreceber/venda/{vendaId:int}/pagamentos` | Registrar quitação pelo número da venda |
| GET | `/api/despesas/categorias` | Consultar categorias |
| GET | `/api/despesas` | Listar despesas |
| GET | `/api/despesas/{id:int}` | Consultar despesa |
| POST | `/api/despesas` | Registrar despesa |
| GET | `/api/emprestimos` | Listar empréstimos em aberto. Use incluirEncerrados=true para ver também os encerrados |
| GET | `/api/emprestimos/resumo` | Agrupar saldos por cliente e produto |
| GET | `/api/emprestimos/{id:int}` | Consultar empréstimo e devoluções |
| POST | `/api/emprestimos/anotacoes` | Registrar anotação avulsa |
| POST | `/api/emprestimos/{id:int}/devolucoes` | Registrar devolução parcial ou total |
| GET | `/api/estoque` | Filtrar movimentos por produtoId, tipo, dataInicio e dataFim |
| GET | `/api/estoque/{id:int}` | Consultar movimento |
| GET | `/api/estoque/resumo-semanal` | Consultar a semana de dataReferencia |
| POST | `/api/estoque/entradas` | Registrar compra e despesa vinculada |
| GET | `/api/produtos` | Consultar produtos e preços |
| PUT | `/api/produtos/{id:int}/precos` | Atualizar precoTroca, precoCompleto e adicionalTransferencia mantendo a modalidade de preço completo |
| GET | `/api/relatorios/diario` | Consultar o dia de data |
| GET | `/api/relatorios/semanal` | Consultar a semana de data |
| GET | `/api/relatorios/mensal` | Consultar o mês de data |
| GET | `/api/relatorios/periodo` | Consultar de dataInicio até dataFim |
| GET | `/api/sincronizacao/dados` | Carregar dados para uso offline |
| POST | `/api/sincronizacao/vendas` | Enviar venda com preço e horário originais |
| POST | `/api/sincronizacao/vendas/{idVenda:guid}/pagamentos` | Enviar pagamento pela chave de sincronização da venda |
| POST | `/api/sincronizacao/emprestimos/anotacoes` | Enviar anotação avulsa |
| POST | `/api/sincronizacao/emprestimos/devolucoes` | Enviar devolução com saldo esperado |
| GET | `/api/vendas` | Consultar histórico de vendas |
| GET | `/api/vendas/{id:int}` | Consultar venda |
| POST | `/api/vendas` | Registrar venda online |

## Exemplo de venda sincronizada

Envie para `POST /api/sincronizacao/vendas`. Os IDs e preços são ilustrativos. Use o catálogo local e gere uma chave por operação no momento do registro. No exemplo, o cliente recebeu dois garrafões da mesma marca e entregou um vazio. O valor recebido é R$ 30 e fica um garrafão emprestado.

~~~json
{
  "idSincronizacao": "80c1f3a9-49fb-4e14-8df9-0590f1ec4e94",
  "clienteId": 2,
  "dataVenda": "2026-12-28T10:30:00-03:00",
  "entrega": true,
  "vaziosDevolvidos": 1,
  "formaPagamento": 1,
  "itens": [
    {
      "produtoId": 2,
      "modalidade": 1,
      "quantidade": 2,
      "precoUnitarioEsperado": 15.00
    }
  ]
}
~~~

- `modalidade` aceita 1 para troca, 2 para completo e 3 para transferência. Na venda completa com preço negociado, informe `precoNegociado`. O adicional de transferência é por unidade. Apenas a troca pode gerar empréstimo.
- Informe `vaziosDevolvidos` mesmo quando for zero. Em troca parcial com marcas diferentes, detalhe `vaziosPorProduto` com `produtoId` e `quantidade`. A soma precisa conferir com o total. Marcas omitidas contam como zero.
- Para recebimento imediato use `formaPagamento` 1 para dinheiro ou 2 para Pix. Para uma pendência, omita a forma de pagamento e use `tipoPendencia` 1 para fiado com `dataVencimento` ou 2 para Pix pendente. Só um fiado por cliente pode permanecer aberto. O sistema registra o recebimento informado pela equipe.
- Para quitar offline, use o GUID da venda na URL e envie um novo `idSincronizacao` do pagamento, `valor` integral, `formaPagamento` e `dataPagamento` original.

## Empréstimos e devoluções

Uma anotação avulsa permite importar o caderno sem criar outra venda. Envie `idSincronizacao`, `clienteId`, `produtoId` e `quantidade`. Informe `dataEmprestimo` se conhecida. Para localizar os saldos de um cliente use, por exemplo, `GET /api/emprestimos?clienteId=2`.

Quando o cliente avisar que o garrafão está vazio, a equipe pode combinar a retirada. Dê baixa quando recolher a unidade da marca correspondente. Para devolver a unidade do exemplo pela sincronização, envie a `POST /api/sincronizacao/emprestimos/devolucoes` o seguinte corpo.

~~~json
{
  "idSincronizacao": "569e268b-7f31-4356-a15b-820077b49953",
  "vendaIdSincronizacao": "80c1f3a9-49fb-4e14-8df9-0590f1ec4e94",
  "clienteId": 2,
  "produtoId": 2,
  "quantidade": 1,
  "saldoEsperado": 1,
  "dataDevolucao": "2026-12-28T16:40:00-03:00"
}
~~~

Use exatamente uma origem. Para uma anotação avulsa, substitua `vendaIdSincronizacao` por `emprestimoIdSincronizacao` com a chave da anotação. O saldo esperado é o saldo anterior à baixa.

## Fila que o frontend deverá implementar

Carregue `clientes`, `produtos`, `contasReceber` e `emprestimos` de `GET /api/sincronizacao/dados`. Respeite `Cache-Control: no-store` e mantenha fora do cache HTTP as respostas privadas. Isole os dados necessários e a fila por usuário. Envie cada venda ou anotação antes das operações dependentes.

| Resposta | Como agir |
|---|---|
| 201 ou 200 no envio | Confirmar criação ou reenvio reconhecido. Remover da fila após salvar a confirmação. |
| 400 | Conferir campos e token CSRF. Evitar repetir o mesmo erro. |
| 401 | Pedir novo login. Retomar apenas com a conta original. |
| 403 | Verificar troca obrigatória e permissão. |
| 409 com `venda_nao_sincronizada` ou `origem_pendente` | Enviar a origem primeiro e tentar novamente. |
| Outros 409 | Recarregar saldo ou preço e apresentar o conflito para revisão. Não sobrescrever uma operação confirmada. |
| 429 | Aguardar antes de tentar outra vez. |
| Rede interrompida ou erro 5xx | Manter a operação pendente e reenviar com a mesma chave, os mesmos dados e o horário original. |

Teste a retomada com dois aparelhos. Confira no histórico que uma venda reenviada gera uma única cobrança e uma única baixa para o item e que uma devolução com saldo antigo não reduz novamente o saldo.
