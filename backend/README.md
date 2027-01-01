# Backend do Simon Águas

[Início](../README.md) · [Referência da API](ROTAS.md)

Os comandos abaixo usam PowerShell. Execute-os dentro de `backend\SimonAguas.API`. Para uma instalação já configurada, vá direto à seção **Iniciar a API**.

## Preparar uma máquina de desenvolvimento

Instale o SDK .NET 10, o MySQL 8 e o Git. Mantenha o servidor MySQL local em execução. Na raiz do repositório, entre na pasta da API.

~~~powershell
Set-Location .\backend\SimonAguas.API
dotnet --list-sdks
dotnet restore
dotnet ef --version
~~~

Se faltar a ferramenta do EF Core, execute `dotnet tool install --global dotnet-ef --version 10.0.16` para a versão desta revisão.

### Conexão local

Use um banco local separado e uma conta MySQL de desenvolvimento. Configure `ConnectionStrings:ConexaoPadrao` no User Secrets do projeto. O formato é `Server=localhost;Database=simon_aguas_portfolio;User ID=USUARIO;Password=SENHA;`. Substitua os campos de exemplo ao digitar a conexão completa no prompt oculto.

~~~powershell
$segredo = Read-Host "Conexão MySQL local completa" -AsSecureString
$anterior = $OutputEncoding
try {
    $OutputEncoding = [System.Text.UTF8Encoding]::new($false)
    @{ 'ConnectionStrings:ConexaoPadrao' = [System.Net.NetworkCredential]::new("", $segredo).Password } |
        ConvertTo-Json -Compress | dotnet user-secrets set
} finally {
    $segredo.Dispose()
    $OutputEncoding = $anterior
}
~~~

User Secrets mantém a configuração fora do Git e grava os dados localmente sem criptografia. Proteja o perfil do Windows. Nunca publique a conexão, o arquivo de segredos, cookies, tokens ou capturas que mostrem senhas.

### Banco e primeiro acesso

Confira o destino antes de aplicar migrações. Faça backup se houver dados que precisem ser preservados.

~~~powershell
dotnet build
dotnet ef migrations list
dotnet run --launch-profile https -- migrar-banco
dotnet run --launch-profile https -- popular-demo
dotnet dev-certs https --trust
~~~

Em banco novo, confira os produtos e as categorias ativas, inclusive **Compra de água**, antes de registrar entradas. As rotas de produtos permitem consultar e reajustar preços. Não há cadastro de produtos pelo catálogo de rotas desta revisão.

Crie apenas as contas necessárias. Configure os identificadores autorizados em User Secrets ou nas variáveis privadas do servidor. Não há cadastro público. Os exemplos abaixo são fictícios.

~~~powershell
dotnet user-secrets set "Acesso:UsuariosAutorizados" "operador-demo"
dotnet run -- criar-usuario operador-demo
~~~

O console pede uma senha temporária duas vezes. Entregue-a em particular ao titular. Cada pessoa define a própria senha. O mínimo é 8 caracteres em Development e 15 fora dele, com máximo de 128, maiúscula, minúscula e número. Prefira uma frase longa e exclusiva.

Para recuperar uma conta, confirme o titular e o banco exibido e use `dotnet run -- recuperar-senha operador-demo`, substituindo o usuário. Essa operação invalida sessões antigas da conta e exige nova troca. Restrinja o acesso ao terminal do servidor.

## Iniciar a API

~~~powershell
dotnet run --launch-profile https
~~~

Mantenha o terminal aberto. O endereço local esperado é `https://localhost:7171/api`. Confira a porta exibida na inicialização. Em outro terminal na mesma pasta, verifique o bloqueio de acesso sem sessão.

~~~powershell
curl.exe -sS -o NUL -w "%{http_code}" "https://localhost:7171/api/clientes"
~~~

O resultado esperado é `401`. Para uma conta ainda temporária, rode `.\TestarPrimeiroAcesso.ps1 -Usuario operador-demo -Alterar` apenas se desejar efetuar a troca. O script solicita confirmação e encerra as sessões dessa conta. Depois, com a senha definitiva, execute `.\TestarSincronizacao.ps1 -Usuario operador-demo`.

## Verificar uma alteração

Pare a API com Ctrl+C antes de recompilar. Os projetos de teste ficam ao lado de `SimonAguas.API`. Evite copiar essas pastas para dentro da API.

~~~powershell
dotnet build -c Release
dotnet test ..\SimonAguas.Testes\SimonAguas.Testes.csproj -c Release
dotnet ef migrations has-pending-model-changes
dotnet ef migrations list
~~~

A primeira verificação do EF compara o modelo ao snapshot. A lista permite verificar se o banco conectado tem migrações pendentes. Confira cada resultado antes de prosseguir.

### Integração com MySQL

Use somente uma instância descartável de desenvolvimento. O teste cria e remove um banco `simon_peps_teste_…` e requer permissão para essas operações. Use uma instância descartável e nunca as credenciais de uma aplicação real.

~~~powershell
dotnet run --project ..\TestePepsMySql\TestePepsMySql.csproj -c Release
~~~

Confira o encerramento com sucesso e a remoção do banco temporário. O projeto exercita compras, custos PEPS, relatórios, sincronização, devoluções e operações simultâneas. O teste de console adicional do PEPS pode ser executado com `dotnet run --project ..\TestePeps\TestePeps.csproj`.

## Conferir os valores

Os preços efetivos e custos de aquisição são informações comerciais e devem ser definidos no ambiente privado. Exemplo fictício: uma venda de três unidades a R$ 20 gera R$ 60; dois itens de custo R$ 8 e um de R$ 10 totalizam R$ 26 de custo e R$ 34 de lucro bruto. O PEPS mantém os custos históricos dos lotes.

- O saldo de caixa considera recebimentos pela data de pagamento menos todas as despesas do período.
- O lucro bruto considera o total vendido menos o custo dos produtos vendidos. O lucro estimado desconta ainda as outras despesas. A compra de água já participa pelo custo dos itens.
- Custo desconhecido pode deixar o lucro sem valor. Custo zero confirmado é válido.

## Antes de publicar

- Separar banco, contas, segredos e dados de teste. Conferir o ambiente Production e inativar acessos de teste. Configurar `ConnectionStrings__ConexaoPadrao` no ambiente protegido do servidor.
- Validar HTTPS, proxy, cookies, limites de requisições e persistência segura das chaves de proteção de dados. Restringir a conta MySQL da API às permissões necessárias.
- Testar backup e restauração em ambiente isolado. Conferir as migrações e o cadastro inicial antes de liberar acesso.
- Testar no celular a troca de conta, a expiração da sessão, a queda de conexão e a retomada sem duplicação. Proteger dados locais e impedir acesso de outra conta à fila.
- Validar com a equipe os procedimentos de entrega. Não usar garrafão vencido. Registrar um aviso no sistema não elimina o risco de contaminação.
