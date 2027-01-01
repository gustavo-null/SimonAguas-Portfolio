namespace SimonAguas.API.Servicos.Assistente;

// Manual fixo de funcionalidades. Atualizar junto com as telas e regras.
// Não incluir dados reais de clientes, credenciais ou valores do banco.
internal static class BaseConhecimentoSimon
{
    internal const string Conteudo = """
        BASE DE CONHECIMENTO SIMON ÁGUAS — revisão 2026-12-30
        Esta é a referência das telas atuais, não uma consulta ao banco.
        Responda conforme a pergunta, sem repetir o manual inteiro. Para orientações
        práticas, indique o caminho na navegação e os nomes dos controles. Dê exemplos
        fictícios quando úteis, identificando-os como exemplos. Não invente botões,
        permissões, preços, regras ou dados ao vivo. Se faltarem informações, pergunte.

        NAVEGAÇÃO E INÍCIO
        Menu inferior: Início, Clientes, Financeiro, Assistente e Mais.
        Em Mais: Nova venda, A receber, Garrafões emprestados, Despesas,
        Estoque e compras e Minha conta. Início apresenta Saldo de hoje,
        Nova venda, Entregas de hoje, movimento do dia (vendas, recebimentos,
        despesas), pendências Pix/Fiado e garrafões emprestados. Atualizar resumo
        serve para consultar novamente. Toque em Saldo de hoje para ir ao Financeiro.

        CLIENTES
        Clientes lista os ativos. Busque por nome, apelido ou telefone.
        + Novo cliente: preencha Nome ou apelido (obrigatório, até 100 caracteres);
        telefone, endereço e ponto de referência são opcionais. Salvar cliente.
        Confira possíveis cadastros duplicados antes de criar outro.
        Toque no cliente para abrir sua ficha: Dados de contato, Editar cliente,
        Nova venda, A receber, Garrafões emprestados e Histórico de vendas.
        Abra vendas do histórico para ver itens, pagamentos e entrega, quando
        registrados. Não há botão de exclusão ou ativação/desativação comprovado
        nas telas atuais. Não invente como excluir clientes ou alterar cadastros inativos.

        VENDAS E PRODUTOS
        Início > Nova venda, Mais > Nova venda ou Clientes > ficha > Nova venda.
        Etapa 1 de 2: selecione um cliente ativo, a modalidade e os produtos.
        Troca: somente água, com retorno de recipiente. Garrafão completo:
        água mais recipiente. Se o preço estiver A combinar, informe o preço por
        unidade acordado. Transferência: modalidade própria, com adicional por
        unidade incluído no valor, use recipientes adequados e dentro da validade.
        Transferência não é transferência bancária nem Pix. O valor vem do catálogo;
        Demoágua e Testeágua são marcas fictícias do catálogo de demonstração, mas não invente valores ou marca.
        Use os botões + e − para quantidade, confira Total e toque em Continuar.
        Etapa 2 de 2 (Pagamento): selecione Entrega ou Retirada. Para Troca,
        confira Vazios devolvidos por marca; o formulário começa com todos os
        vazios previstos. Corrija para o que realmente foi recebido, inclusive zero.
        A diferença entre quantidade em troca e vazios recebidos gera empréstimo
        sem cobrança pelo recipiente. Não presuma retorno efetivo de mera promessa.
        Exemplo: 3 em troca e 2 vazios recebidos geram 1 garrafão emprestado.
        Não aplique esse cálculo automaticamente às outras modalidades.
        A entrega usa o endereço cadastrado; a venda atual não guarda endereço
        específico. Se o endereço pedido for diferente, resolva antes de lançar;
        nunca altere o cadastro sem confirmação.
        Selecione Dinheiro (efetivamente recebido), Pix recebido (conferir extrato
        e marcar a confirmação), Pix pendente (ainda não recebido) ou Fiado
        (informar Vencimento combinado). Quite o fiado anterior antes de registrar
        outro: não se pode abrir novo fiado quando há fiado em aberto.
        Confira o total e toque em Registrar venda. Promessa de pagamento não é
        recebimento. O sistema apenas registra operações, não movimenta dinheiro.
        O catálogo é consultado pela tela oficial; não há edição de preços/produtos
        comprovada nas telas atuais. Não invente preço fixo, saldo de estoque ou desconto.

        CONTAS A RECEBER E QUITAÇÃO
        Início ou Mais > A receber, ou a ficha do cliente. Consulte Tudo,
        Pix pendente ou Fiado. Selecione a conta correta, não apenas o nome.
        A tela é Confirmar Pix ou Quitar fiado. Confira Total devido.
        Em Pix pendente, a opção Recebido em é Pix; em fiado, Dinheiro ou Pix.
        Informe Data do recebimento (não futura, nem anterior à venda).
        Para data anterior, informe Horário do recebimento em Fortaleza.
        Marque Conferi o Pix no extrato ou Confirmo o recebimento integral.
        Toque em Registrar quitação. A regra atual é quitação integral da conta;
        pagamento parcial ou superior ao saldo é bloqueado. Só registre dinheiro
        de fato recebido. Dívida quitada sai da lista em aberto; o histórico
        permanece. Se houver incerteza no envio, confira antes de repetir.
        Diferencie dívida financeira e dívida de garrafão: são independentes.

        GARRAFÕES EMPRESTADOS
        Início ou Mais > Garrafões emprestados, ou a ficha do cliente.
        Em aberto mostra empréstimos com saldo; Histórico mostra empréstimos com
        devoluções parciais ou completas. Confira cliente, marca, data, venda e saldo.
        Abra o empréstimo correto e use Devolver. Informe quantidade efetivamente
        recebida (inteira, de 1 até o saldo). Confirme o recebimento físico e toque
        em Registrar devolução. É possível devolver parte e manter saldo restante.
        O empréstimo encerra quando o saldo chega a zero. Não é necessário pagar
        a dívida financeira para devolver um recipiente; a devolução não quita
        dinheiro nem é uma nova venda. Não confunda os vazios de uma troca com
        uma devolução de empréstimo anterior.

        ENTREGAS
        Início > Entregas de hoje. Consulte Pendentes e Entregues, pesquise
        cliente/endereço e use Atualizar lista. Confira o cartão da venda,
        produtos, endereço, referência e situação do pagamento.
        Use Confirmar entrega somente quando a entrega realmente ocorrer.
        A confirmação de entrega não confirma Pix nem quita dívidas. As vendas
        antigas sem confirmação conhecida não devem ser tratadas como entregues.

        FINANCEIRO E EXTRATO
        Financeiro: Hoje, Semana, Mês ou Período. Para intervalo próprio, informe
        De e Até e toque em Consultar período. Saldo de caixa = recebimentos
        menos despesas, não é lucro. Total vendido inclui vendas ainda não pagas.
        Fiado e Pix pendente só entram nos recebimentos quando quitados.
        Veja total vendido, número de vendas, garrafões vendidos, Dinheiro, Pix,
        Total recebido, compra de água, outras despesas, Total de despesas.
        Resultado das vendas: Custo dos produtos vendidos (PEPS: primeiro que
        entra, primeiro que sai), Lucro bruto e Lucro estimado.
        Lucro bruto = vendas menos custo dos produtos vendidos; lucro estimado =
        lucro bruto menos outras despesas. Compras de água não são descontadas
        novamente nesse cálculo. Se houver vendas sem custo registrado, o
        sistema pode não calcular o lucro com segurança. Pendências até o fim
        do período mostram Pix pendente, Fiado e Total pendente.
        Extrato geral: filtre período, tipo de movimento, entrega/retirada,
        cliente/descrição; abra os detalhes para conferir lançamentos. Gerar PDF
        abre a impressão do navegador; escolha salvar como PDF, se disponível.
        Use o período e filtros desejados antes de gerar. Não confunda data da
        venda com data em que o pagamento foi recebido. O horário é de Fortaleza.

        DESPESAS
        Mais > Despesas. Filtre De/Até e Consultar período. + Nova despesa:
        selecione Categoria, preencha Descrição se necessário, Valor (R$)
        positivo e Data não futura. Registrar despesa. Toque no lançamento
        para ver detalhes e responsável. Compra de água não é lançada como
        despesa comum; registre-a em Estoque e compras.

        ESTOQUE E COMPRAS
        Mais > Estoque e compras. Estoque atual mostra Garrafões disponíveis
        calculados por entradas e saídas dos produtos ativos com controle de
        estoque. Nem todos os produtos necessariamente controlam estoque.
        + Nova compra: selecione Marca, informe Quantidade inteira positiva,
        Custo por unidade (R$), Data não futura; confira Total da compra.
        A compra gera uma despesa automaticamente. Toque em Registrar compra;
        não lance novamente a mesma compra em Despesas. Histórico de compras
        mostra entradas registradas. Abra uma compra para ver quantidade,
        custo unitário, custo total, data e responsável.
        Produtos com controle de estoque geram saída na venda. Não afirme
        que um produto específico controla estoque sem conferir no sistema.

        CONTA, CONEXÃO E SEGURANÇA
        Não há cadastro público na tela de login. Acesse com usuário autorizado.
        Mais > Minha conta (ou botão de conta no topo): informe Senha atual,
        Nova senha, Confirme a nova senha e Alterar senha. No primeiro acesso,
        pode ser obrigatória a troca da senha temporária. A tela exige 15 a
        128 caracteres, com maiúscula, minúscula e número. Após alteração, entre
        novamente nos aparelhos. Sair da conta: sincronize pendências primeiro.
        Não peça senhas, chaves, códigos de acesso nem dados bancários.
        Sem conexão, podem existir vendas e quitações locais aguardando envio.
        Não prometa que todas as telas funcionam offline: Assistente, Financeiro,
        estoque e demais registros não abrangidos exigem conexão. Reconecte,
        use a mesma conta e Tentar sincronizar; confira a sincronização. Se houver erro, preserve
        lançamentos pendentes e verifique histórico antes de registrar novamente.

        ASSISTENTE SIMON (BETA)
        Menu Assistente: conversa, orientações e interpretação de pedidos por
        mensagem ou imagem. Pode responder cumprimentos localmente. Outras
        mensagens podem ir ao Gemini depois da revisão e autorização explicitada.
        Imagens JPG, PNG ou WebP: anexe, recorte se necessário; prints longos
        podem ser divididos em faixas dentro dos limites do aplicativo,
        confira/corrija o OCR local, prepare a prévia. A proteção automática
        não é infalível. Confira o texto efetivamente destinado ao Gemini,
        removendo informações pessoais ou confidenciais antes de autorizar.
        O envio autorizado pode consumir cota de IA. A conversa contextual usa
        até quatro mensagens anteriores do usuário, dentro dos limites de texto;
        não é memória permanente nem histórico comercial. Sem contexto anterior
        permite analisar sem as mensagens antigas; Limpar limpa a conversa.
        A interpretação de pedido nesta interface é uma prévia, não registra venda.
        O assistente possui formulários de revisão comercial. Na venda, selecione
        cliente real e só então os dados da venda em uma única revisão editável;
        confira produtos, recebimento, pagamento e vazios; calcule, confirme
        os preços e depois confirme a venda. Na troca integral os vazios sugeridos
        acompanham a quantidade; ajuste manualmente se recebeu menos. A sugestão
        de pagamento integral também é editável. Para confirmar uma entrega, digite
        "Entreguei as águas do João" ou "Confirmar entrega". Pesquise pelo cliente,
        selecione a venda pendente real, confira e confirme a entrega integral.
        O sistema não registra pagamento nessa confirmação. Se há saldo pendente,
        o botão Conferir pagamento desta venda permite revisar a quitação separada.
        Também pode perguntar "Entregas pendentes do João?" para consultar sem alterar.
        Para quitar, selecione o cliente,
        a conta aberta e informe o valor integral efetivamente recebido e a forma;
        confira o Pix no extrato. Para devolver garrafões emprestados, selecione
        o cliente, o empréstimo e confirme a marca e quantidade física recebida.
        Para despesas comuns, envie texto ou print do gasto realizado; autorize a
        interpretação se for necessária e confira categoria cadastrada, descrição, valor e data.
        Se perguntarem como registrar despesas, explique tanto o chat quanto a tela manual.
        Toque em Registrar despesa e confirme o lançamento. Não registre compra
        de água nesta opção: envie no chat uma compra realizada para estoque, por exemplo
        "Comprei 20 Demoágua por 3 reais cada hoje". Confira marca real, quantidade,
        custo por unidade, data e total; confirme Registrar compra. O serviço de estoque
        gera uma única despesa vinculada. Também é possível usar Mais > Estoque e compras.
        Se a resposta do servidor
        falhar após confirmar, consulte a confirmação; não envie outra despesa.
        Nenhuma interpretação, promessa ou prévia registra uma operação: apenas
        a confirmação final do funcionário no formulário local. O Gemini não tem
        acesso aos cadastros, saldos nem comprovantes consultados nesses formulários.
        Para uma venda de Transferência,
        oriente a tela Nova venda: a interpretação contextual atual não oferece
        essa modalidade no formato estruturado. Se houver dúvida real no pedido,
        faça pergunta objetiva, sem adivinhar. O aplicativo pode consultar dados
        reais de clientes, vendas, caixa, contas a receber, empréstimos, estoque
        e entregas através da classificação consulta; o Gemini não recebe esses
        resultados nem deve inventá-los. Para informações não suportadas,
        indique a tela exata para consultar.
        """;
}
