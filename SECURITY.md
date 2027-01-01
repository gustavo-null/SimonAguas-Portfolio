# Segurança e privacidade — edição de portfólio

Reporte problemas ao mantenedor pelo canal privado do GitHub (quando disponível). Não inclua dados pessoais, tokens, credenciais ou informações de instalações reais em issues públicas. Reproduza exclusivamente na demonstração.

## Limites e configuração

- Esta edição foi feita para execução local com dados fictícios. Não vincule a servidores, bancos ou deploys comerciais.
- `BancoPortfolio` rejeita conexão que não aponte para o esquema `simon_aguas_portfolio` em loopback, porta 3306. Não use túneis ou proxies que redirecionem esse destino a outro banco. Use uma conta restrita ao esquema de demonstração.
- Configure os usuários autorizados e senhas somente no ambiente local. User Secrets não é armazenamento criptografado.
- Use HTTPS; a aplicação exige cookies seguros e proteção CSRF. Não desative validação TLS.
- O código mantém suporte genérico a proxy reverso; modos de confiança na borda requerem isolamento de rede e validação de cabeçalhos. Não são necessários para execução local.
- Chaves de Data Protection persistidas devem ficar em diretório privado e fora do Git e wwwroot. Permissão de arquivo não equivale a criptografia em repouso.
- O cache offline minimiza campos e expira de acordo com a sessão. A fila de operações permanece no dispositivo até sincronizar. Não há proteção contra acesso ao perfil local ou contra XSS. Use somente dados de teste e um dispositivo confiável.
- O OCR é local ao servidor da aplicação. A filtragem por padrões pode deixar escapar dados pessoais; confira o texto antes de autorizar qualquer chamada externa. Não envie dados reais a provedores de IA.

## Verificação

Execute os testes .NET, Node e integração MySQL em ambiente descartável, valide dependências e imagem de container, faça revisão de código e verifique permissões antes de disponibilizar uma instância. Revogue qualquer segredo divulgado anteriormente — remover do Git não o torna seguro novamente.

A auditoria desta edição é estática e limitada. Veja [o relatório](docs/AUDITORIA-PORTFOLIO.md). Não é certificação de segurança nem autorização para operar com dados reais.
