<p align="center"><img src="frontend/public/brand.png" alt="Simon Águas" width="270"></p>

# Simon Águas | Portfólio

Sistema demonstrativo de gestão comercial para uma distribuidora de água mineral, desenvolvido em **C# e .NET 10**, com interface responsiva e assistente de operações em linguagem natural.

Esta é uma edição independente para avaliação técnica. Os clientes, marcas de produtos, preços e exemplos são fictícios. Não contém uma cópia do banco comercial, credenciais, histórico Git original ou integração com o serviço em produção.

## Funcionalidades

- Clientes, histórico de vendas, entregas e empréstimos de garrafões.
- Produtos, reajustes, estoque e cálculo de custos PEPS.
- Vendas à vista e a prazo, pagamentos, despesas e relatórios financeiros.
- Interface mobile-first, tema escuro, PWA e fila offline para operações compatíveis.
- Assistente Simon: consultas locais, interpretação de mensagens e OCR, revisão de vendas, quitações, devoluções, cadastros e alterações administrativas.
- Integração opcional com Gemini: prévia do texto, minimização de informações e confirmação explícita antes de operações persistentes.

## Stack

| Camada | Tecnologias |
| --- | --- |
| Backend | ASP.NET Core Web API / C# / .NET 10 |
| Banco | MySQL, Entity Framework Core, migrations |
| Autenticação | ASP.NET Core Identity, cookies seguros, CSRF |
| Frontend | HTML, CSS, JavaScript, Service Worker |
| Assistente | Gemini API (opcional), Tesseract OCR local |
| Testes | xUnit, ASP.NET Core TestHost, Node.js |
| Container | Docker multi-stage |

## Arquitetura

```mermaid
flowchart LR
    UI["PWA / navegador"] --> API["ASP.NET Core API"]
    API --> AUTH["Identity e validações"]
    API --> EF["EF Core"]
    EF --> DB[("MySQL local / demo")]
    API --> OCR["OCR local"]
    OCR --> PREVIA["Prévia e proteção"]
    API --> PREVIA
    PREVIA -->|"Após autorização"| IA["Gemini opcional"]
    IA --> REV["Revisão / confirmação"]
    REV --> API
```

O modelo não recebe acesso direto ao banco. A API valida os dados e executa as operações permitidas. Consultas reconhecidas localmente não precisam chamar o modelo. A filtragem de dados não é anonimização perfeita: utilize apenas conteúdo sintético nesta edição.

## Executar localmente

Requisitos: SDK .NET 10, MySQL 8 local na porta 3306, Node.js para os testes de frontend e (para imagens) Tesseract com idioma português.

1. Crie **um banco novo**, exclusivo da demonstração, no MySQL local:

   ```sql
   CREATE DATABASE simon_aguas_portfolio CHARACTER SET utf8mb4;
   ```

   Use uma conta MySQL local dedicada, com permissões somente nesse esquema. Não reutilize a conexão de um sistema real.

2. Na raiz do projeto:

   ```powershell
   cd backend/SimonAguas.API
   dotnet restore
   dotnet dev-certs https --trust
   ```

3. Configure a conexão com o prompt oculto abaixo. Consulte [o exemplo](docs/appsettings.Example.json). O User Secrets é separado de outros projetos, mas não oferece criptografia em repouso.

   ```powershell
   $entrada = Read-Host "Conexão completa do MySQL local de demonstração" -AsSecureString
   try {
       $claro = [System.Net.NetworkCredential]::new("", $entrada).Password
       @{ 'ConnectionStrings:ConexaoPadrao' = $claro } | ConvertTo-Json -Compress | dotnet user-secrets set
   } finally {
       Remove-Variable claro -ErrorAction SilentlyContinue
       $entrada.Dispose()
   }
   dotnet user-secrets set "Acesso:UsuariosAutorizados" "operador-demo"
   ```

4. Crie as tabelas, os cadastros fictícios e seu usuário de demonstração:

   ```powershell
   dotnet run --launch-profile https -- migrar-banco
   dotnet run --launch-profile https -- popular-demo
   dotnet run --launch-profile https -- criar-usuario operador-demo
   dotnet run --launch-profile https
   ```

   O console solicita a senha temporária da conta; altere-a no primeiro login. Não há senha padrão publicada. Abra **https://localhost:7171**. A carga de exemplo cria dois clientes sem telefones, dois produtos e três categorias; não insere pagamentos nem vendas. Para testar estoque controlado, registre uma compra fictícia antes de vender.

5. **Opcional:** configure sua própria chave Gemini pelo User Secrets sem colar a chave em arquivos ou no histórico de comandos. O modelo pode ser configurado por `Gemini:Modelo`. Confira disponibilidade e termos do provedor. Para testar OCR, instale Tesseract e o idioma `por`. Sem chave, a interpretação local e as funcionalidades comerciais permanecem disponíveis; chamadas que exigem API externa não funcionarão.

Para detalhes do console e das rotas: [guia do backend](backend/README.md) e [referência da API](backend/ROTAS.md).

## Testes

Na raiz:

```powershell
dotnet test backend/SimonAguas.Testes/SimonAguas.Testes.csproj -c Release
node --test frontend/testes/*.cjs
dotnet list backend/SimonAguas.API/SimonAguas.API.csproj package --vulnerable --include-transitive
dotnet list backend/SimonAguas.Testes/SimonAguas.Testes.csproj package --vulnerable --include-transitive
```

A suíte frontend abrange navegação, privacidade offline e operações do assistente. A suíte .NET inclui testes de domínio, HTTP, segurança, interpretação, confirmação e isolamento da edição demonstrativa. O teste de integração MySQL é separado; veja o guia do backend. ### Resultado da validação — 01/01/2027

| Verificação | Resultado |
| --- | --- |
| .NET / xUnit (Release, máquina do mantenedor) | 1.054 aprovados, 0 falhas |
| JavaScript / Node.js | 9 resultados aprovados, 0 falhas |
| NuGet API e testes, incluindo dependências transitivas | Nenhum pacote vulnerável reportado pelas fontes consultadas |
| MySQL real, OCR/Gemini e container completo | Validação funcional integrada ainda pendente nesta edição |

Os testes .NET e a auditoria NuGet foram executados pelo mantenedor localmente; os resultados foram registrados a partir das saídas fornecidas. A suíte Node foi reexecutada durante a revisão. O teste de preço passou após trocar a marca antiga pelo nome fictício em maiúsculas; a forma com espaços internos da marca não foi revalidada. A análise de dependências é uma fotografia das fontes consultadas, não certificação de segurança.

## Segurança e privacidade

- Sem cadastro público de contas. Autorização configurável, bloqueio de tentativas e troca de senha inicial.
- Cookie seguro, HTTPS e CSRF; confirmação explícita em operações administrativas.
- Isolamento por banco local, porta de desenvolvimento e User Secrets exclusivos.
- Prevenção de duplicidade, validações e recuperação de confirmação.
- Cache offline minimizado e limitado pela sessão; não é criptografia local.
- OCR no servidor; revisão antes de autorizar a transmissão de texto ao Gemini.

Leia [SECURITY.md](SECURITY.md), [operações administrativas](docs/assistente-administracao.md) e [relatório de auditoria](docs/AUDITORIA-PORTFOLIO.md).

## Autor

Gustavo — estudante de Engenharia de Software. [GitHub: gustavo-null](https://github.com/gustavo-null).

Código apresentado para avaliação de portfólio. O mantenedor confirmou em 01/01/2027 possuir autorização para publicar o código, o nome, a logo e o mascote nesta edição. A autorização não equivale a uma licença de redistribuição por terceiros. Até a definição expressa de uma licença, ficam reservados os direitos do software e da identidade visual. A fonte DM Sans acompanha sua própria licença OFL.
