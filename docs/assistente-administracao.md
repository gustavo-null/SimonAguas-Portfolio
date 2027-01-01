# Administração pelo Assistente Simon

Com a conta autorizada e o assistente habilitado, digite um dos comandos abaixo.
Os dados são preparados no navegador, consultados e validados pela API do próprio
Simon Águas, sem Gemini nem consumo da sua cota.

| Comando de exemplo | Ação |
| --- | --- |
| Tabela de preços | Consulta os valores cadastrados. |
| Altere o preço da Demoágua de troca para 7,50 | Prepara um reajuste. |
| Ajustar preços | Abre o formulário para escolher produto, modalidade e valor. |
| Cadastre cliente Lara Demonstração | Prepara novo cadastro. |
| Cadastre cliente Lara Demonstração, telefone 88900000009, endereço Rua Fictícia | Preenche os campos identificados por rótulos explícitos. |
| Atualize cliente Lara Demonstração | Escolhe um cadastro ativo e permite editar seus dados. |

Os exemplos são fictícios. Nenhuma alteração ocorre ao enviar a mensagem:
é preciso conferir os dados, solicitar a revisão e clicar em **Confirmar**.
Revisões são protegidas, vinculadas à conta e expiram após dez minutos.

- O cadastro reaproveita a validação de nome, telefone e duplicidade já existente.
  A edição seleciona um ID real, apresenta antes/depois e revalida duplicidades.
- O preço é atualizado no catálogo de produtos, nunca nas vendas registradas.
  Transferência tem um adicional sobre a troca; o resumo mostra ambos os valores.
  Produtos com preço completo negociado mantêm essa modalidade. Alterar o
  preço de uma venda existente não faz parte desta funcionalidade.
- Não são criadas tabelas nem migrations. O reajuste não cria um histórico
  permanente de preços. Vendas offline com preço antigo podem exigir revisão.
- As revisões ficam em memória no chat. Se não houver resposta conclusiva,
  confira a mesma confirmação enquanto válida ou os registros no sistema;
  não crie outra operação sem verificar o resultado.
- As rotas exigem login, CSRF, assistente habilitado e limite de requisições.
  A confirmação não executa comandos gerados pelo provedor externo.

Validação local:

```powershell
dotnet test .\backend\SimonAguas.Testes\SimonAguas.Testes.csproj -c Release
node .\frontend\testes\OperacoesAssistenteTestes.cjs
```

## Interpretação contextual (Gemini e OCR)

Comandos administrativos simples continuam sendo interpretados no próprio
aplicativo, sem gastar cota. Para linguagem livre ou várias solicitações, o
fluxo de prévia protegida exige autorização antes do envio ao Gemini. OCR
continua local: só o texto revisado e protegido poderá ser enviado. A proteção
automática é heurística; confira a prévia e retire dados pessoais não mascarados.
O modelo não recebe a lista de clientes, catálogo, credenciais ou acesso de escrita.
Nomes, telefones, endereços e referências sugeridos só são recuperados de
marcadores locais correspondentes. Nomes declarados com sufixo numérico
(ex.: Larissa Teste 2027) também são protegidos. Se a IA omitir o nome de um
novo cliente, uma única declaração explícita na mensagem atual pode ser
recuperada localmente, inclusive apresentações como "Meu nome é" e "Me chamo".
Repetições do nome identificado no cabeçalho do print também são mascaradas.
Uma referência explicitamente rotulada e única pode ser recuperada do texto atual
se a IA a omitir em um cadastro único com nome declarado; nomes e referências
ambíguos ou marcadores inválidos exigem preenchimento.

Quando uma sugestão contextual tem os campos obrigatórios e o alvo definidos,
a interface solicita a revisão automaticamente ao próprio Simon Águas e mostra
o resultado para confirmação. Não há gravação automática: **Confirmar** continua
obrigatório; **Editar dados** permite corrigir a prévia e campos faltantes
continuam no formulário. Comandos locais mantêm sua revisão manual.

Exemplos (dados fictícios):
- "Quero cadastrar uma cliente chamada Lara Fictícia, telefone 88900000009."
- "Atualize cliente João Teste, telefone: 88900000009."
- "Aumente todas as trocas em 10%."
- "Reduza o preço da Demoágua de troca em R$ 1."
- "Cadastre cliente Lara Fictícia e aumente todos os preços de troca em 10%."

Até cinco sugestões administrativas independentes podem ser abertas e
revisadas separadamente. A interface não executa automaticamente a próxima.
Pedidos mistos com vendas, despesas, pagamentos ou outras operações
comerciais devem ser separados. Em edição, campos ausentes mantêm o cadastro
atual; se a identificação não for única, selecione a pessoa e confira os campos.

Reajuste coletivo ou individual: escolha escopo e modalidade, valor final,
diferença em reais ou percentual. Valores negativos são permitidos para
reduções por diferença/percentual. O servidor calcula os novos preços,
arredonda percentuais aos centavos, mostra antes/depois, valida o catálogo e
confirma o lote em uma transação serializável. O escopo coletivo inclui todos
os produtos ativos (máximo de 50); se houver completo negociado no escopo,
o lote inteiro é recusado. Não há alteração dos itens de vendas existentes.
A revisão expira em dez minutos e é vinculada à conta. O reenvio da mesma
confirmação não aplica novamente o percentual enquanto os preços
correspondem ao resultado revisado.
