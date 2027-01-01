# Revisão de segurança e privacidade | versão candidata

**Estado em 01/01/2027: revisão final de conteúdo concluída; publicação pública não realizada e condicionada à decisão do proprietário sobre metadados e à aprovação explícita.**

## Escopo e método

A edição demonstrativa foi obtida da árvore rastreada do projeto e sanitizada separadamente. Foram incorporadas proteções de autorização, dados, cookies, cache offline e container. O histórico original não foi importado.

A conferência remota da revisão inicial confirmou 251 arquivos rastreados, sem truncamento da árvore Git: 250 blobs idênticos à cópia auditada e um arquivo de teste com substituição da marca antiga pelo nome fictício em maiúsculas, BOM UTF-8 e linhas vazias finais. O hash do blob alterado conferiu com o conteúdo recebido. Não houve novos arquivos ou arquivos faltantes. A revisão documental posterior não altera o código da aplicação.

Triagem automatizada dos arquivos de texto e revisão direcionada de configurações, exemplos, controladores/serviços sensíveis, testes, migrations e documentação. Busca por padrões de chaves privadas, tokens de provedores, URLs de banco, domínios de produção, atribuições de credenciais e contatos. Na preparação, foram inspecionados também os metadados e formatos das imagens e fontes. A revisão não é uma auditoria manual independente linha por linha, pentest ou certificação.

## Histórico e superfícies GitHub

- Repositório de portfólio confirmado privado.
- A revisão inicial tinha somente a branch main, um commit raiz (sem pais) e nenhuma tag nas referências retornadas. Não foram encontradas issues, pull requests, releases, execuções de Actions ou artefatos nas coleções consultadas.
- O commit raiz inclui um endereço de e-mail pessoal do mantenedor nos campos de autor e committer. O endereço não é reproduzido neste relatório. A visibilidade pública também expõe metadados Git, não apenas os arquivos. Recomenda-se usar endereço de privacidade (noreply) e criar histórico limpo independente, com autorização explícita; simples remoção da branch não garante inacessibilidade de objetos antigos. Alternativamente, o titular pode aceitar expressamente a exposição do próprio endereço. Nenhuma reescrita de histórico foi executada.
- Não foram exportados dumps, backups, registros reais, arquivos de segredos, histórico original ou configurações operacionais da hospedagem. A API de integração não permite inspecionar todos os ajustes administrativos ou segredos da conta, objetos não referenciados, caches ou integrações externas.

## Resultados

| Gravidade | Área | Resultado / tratamento |
| --- | --- | --- |
| Crítica, se credenciais reais fossem expostas | Segredos | Nenhuma correspondência aos padrões de chaves PEM, tokens conhecidos e URLs de banco ou domínio de produção na árvore auditada. Atribuições literais detectadas são vetores fictícios de testes. Isso não prova ausência universal de segredos. Credenciais de produção divulgadas fora do repositório devem ser rotacionadas pelo titular; não houve alteração de produção. |
| Alta | Metadados de privacidade | E-mail pessoal nos metadados do primeiro commit; decisão do titular pendente antes da publicação. |
| Alta | Acesso a instalações reais | Novo User Secrets ID, cookies e porta HTTPS distintos, esquema de demonstração obrigatório em loopback:3306. Não use túneis, redirecionamentos nem as credenciais de um sistema real. |
| Alta | Dados pessoais e comerciais | Sem exportações do banco; marcas de produto e carga fictícias. Testes preservam vetores sintéticos para avaliar filtragem; quatro ocorrências de e-mail são exemplos reservados. Não realize contato nem use dados reais. |
| Alta | Autorização / privacidade | Lista configurável de contas, sem cadastro público de usuários, cookies seguros, CSRF, prévia/confirmação e cache minimizado. A suíte .NET foi validada localmente, não substitui avaliação integrada com banco real. |
| Média | Dependências e container | NuGet não reportou vulnerabilidades nas dependências diretas/transitivas da API e testes nas fontes consultadas. Scanner da imagem de container e testes integrados ainda pendentes. |
| Média | IA e OCR | OCR local, prévia e autorização; filtragem por padrões não equivale a anonimização. Fluxo completo com serviço externo, OCR e banco nesta edição não foi executado nesta revisão. |
| Média | Direitos dos assets | Imagens de marca e mascote mantidas; o mantenedor confirmou possuir autorização para publicar código, nome, logo e mascote (01/01/2027). Fonte DM Sans com licença OFL preservada. Não foi concedida licença geral de redistribuição a terceiros. |
| Média | Rede | Suporte genérico a proxy e armazenamento de chaves; configuração de demonstração local, não validada para disponibilização de instância pública. |

## Testes e evidências

- .NET Release / xUnit: **1.054 aprovados, 0 falhas, 0 ignorados**, conforme saída do mantenedor em 01/01/2027; build bem-sucedido em 9,1s. O teste de preço foi ajustado ao catálogo fictício; a variante com espaços internos não foi revalidada.
- Node.js: **9 resultados aprovados, 0 falhas**, reexecutados durante a revisão. Sintaxe JavaScript e referências de assets validadas na preparação.
- NuGet: API e projeto de testes, incluindo dependências transitivas, sem pacotes vulneráveis reportados pelas fontes consultadas na execução local de 01/01/2027.
- Imagens e fontes: cinco imagens e duas fontes válidas na preparação; triagem de metadados e OCR sem contato pessoal evidente.
- O revisor não executou .NET localmente por falta de SDK no ambiente de revisão; os resultados .NET/NuGet são evidências fornecidas pelo mantenedor, não execução independente.
- Não houve validação dinâmica integral desta edição com MySQL, Gemini, Tesseract e container, teste de carga, pentest ou scanner da imagem. Não se deve inferir segurança absoluta ou ausência de vulnerabilidades desconhecidas.

## Antes de alterar a visibilidade

1. Decidir sobre o e-mail pessoal presente no histórico e aprovar a publicação explicitamente. Se desejar omiti-lo, preferir novo histórico em repositório limpo sem objetos antigos; não fazer fork/importação do projeto original.
2. Recomenda-se validar a instalação local completa, carga fictícia, login, OCR e operações do assistente, além de verificar a imagem de container e repetir auditorias de dependências periodicamente.
3. Conferir as permissões, a ausência de integrações de deploy e a política de licença. A autorização da identidade visual foi informada pelo mantenedor, não verificamos documentos de titularidade de maneira independente.
4. Rotacionar segredos anteriormente divulgados fora do GitHub em procedimento separado, autorizado pelo proprietário.

Nenhum acesso ou alteração do ambiente Railway ou banco comercial foi realizado nesta preparação. O repositório original permanece fora do escopo de escrita.
