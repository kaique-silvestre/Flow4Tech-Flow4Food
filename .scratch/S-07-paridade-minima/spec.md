# Paridade mínima (Fase 4)

Fatia: S-07
Aberta: 2026-12-09
Fechada: em andamento
Tickets: F4-0222..F4-0238

Status: ready-for-agent. Itens *(proposta)* foram decididos pelo assistente e valem até o dono vetar. Origem: R7 de `06-roadmap.md`, F8, F9, F10, F15, F17 e F18.1/F18.2 de `02-features.md`, `02c` (cobertura do sistema atual), `02d` (permissões), `02f` (avisos), `08` (migração).

## Problem Statement
O sistema novo já vende (Fase 2) e controla o estoque (Fase 3), mas o dono ainda não pode desligar o sistema antigo. Faltam as telas que ele usa para **saber como foi o dia e o mês**: relatórios nominais (vendas do dia, fechamento de caixa, DRE, CMV, perdas e cortesias, vendas por garçom), o dashboard, as contas a pagar nascidas das compras, as comissões dos garçons, o calendário e os saldos em aberto vindos do legado. Sem isso, o restaurante teria de manter os dois sistemas e conferir números na mão.

## Solution
O dono abre o painel e vê o dia (faturamento, ticket médio, CMV, lucro estimado, comandas abertas, caixa) com pendências que só aparecem para quem pode agir. Consulta cada relatório do sistema antigo por período, unidade, operador e método, e exporta. As compras recebidas geram contas a pagar com parcelas, que o financeiro paga (total ou parcial). Cada comanda fechada gera a comissão do garçom, que acumula como dívida até ser paga. Um calendário mostra eventos, tarefas, vencimentos e entregas. A gestão de usuários e perfis ganha o que faltava para igualar o sistema antigo, e clientes, comissões em aberto e saldos pendentes entram por planilha. Todo dia fechado gera um resumo, e um painel ao vivo mostra a casa agora no celular. O critério final é provar que os números batem com os do sistema antigo para o mesmo período, com dados reais importados.

## User Stories
Relatórios
1. Como dono, quero o relatório de vendas do dia, para saber quanto a casa faturou hoje.
2. Como dono, quero o histórico de comandas (abertas, fechadas, canceladas) por período, imutável, para consultar qualquer dia passado.
3. Como gerente, quero o relatório de fechamento de caixa com valor esperado, informado e diferença por turno e operador, para conferir o dinheiro.
4. Como dono, quero um DRE gerencial por período e unidade (receita, CMV, despesas, resultado), para saber se a casa dá lucro.
5. Como dono, quero o CMV por produto, para saber quanto custa cada prato vendido.
6. Como gerente, quero o relatório de perdas e cortesias com motivo e responsável, para controlar desperdício e brindes.
7. Como gerente, quero vendas por garçom, para saber quem vende o quê.
8. Como dono, quero os produtos mais vendidos e as vendas por produto, para decidir o que destacar ou tirar.
9. Como gerente, quero o pico de vendas por horário e dia da semana, para dimensionar a equipe.
10. Como gerente, quero filtrar todo relatório por período, unidade, operador, método de pagamento e categoria.
11. Como dono de várias unidades, quero ver cada unidade e o consolidado, para comparar.
12. Como dono, quero comparar um período com o anterior, para ver se estamos melhorando.
13. Como contador, quero exportar qualquer relatório em CSV, para levar ao escritório; a exportação exige permissão e é auditada.
14. Como gerente sem permissão de custos, quero que CMV, lucro e margem fiquem ocultos para mim, para não expor o que não posso ver.
15. Como dono, quero que o relatório de um dia fechado nunca mude depois, para confiar nos números.
16. Como dono, quero que um relatório grande não deixe o salão lento, para operar normalmente enquanto consulto.

Dashboard e painel
17. Como dono, quero faturamento de hoje, de ontem, do mês e do mês anterior, para ter o placar.
18. Como dono, quero ticket médio, CMV e lucro estimado do dia, para ver a saúde do dia.
19. Como gerente, quero comandas abertas com tempo aberto e as fechadas hoje, para achar comandas esquecidas.
20. Como gerente, quero faturamento por hora, mapa de calor do mês e formas de pagamento do dia.
21. Como gerente, quero garçons do dia e top garçons; top produtos por faturamento com CMV%.
22. Como dono, quero estoque em atenção, compras agendadas, cortesias e perdas do mês, comissões a pagar, histórico diário e resumo anual.
23. Como usuário, quero uma lista "a fazer" com estoque abaixo do limite, contas vencendo ou atrasadas, caixa aberto há muito tempo, divergências a aprovar, compras a receber e comissões a pagar, cada uma levando à tela de resolução.
24. Como usuário, quero ver só as pendências que minha permissão permite resolver.
25. Como dono, quero escolher quais widgets aparecem para cada perfil.
26. Como dono, quero abrir no celular o painel ao vivo ("como está a casa agora") com comandas abertas e paradas, faturamento da hora e do dia, caixa e estoque crítico, para acompanhar de fora.
27. Como dono, quero que o painel ao vivo se atualize sozinho sem custo alto de leitura, para não pagar caro por isso.
28. Como dono, quero receber o resumo do dia ao fechar o dia operacional (faturamento, ticket, comandas, CMV, caixa, formas de pagamento, estoque crítico), comparado com o mesmo dia da semana anterior e a média de quatro semanas.
29. Como dono, quero escolher quem recebe o resumo e o que ele mostra; o corpo não traz dados pessoais de clientes.

Contas a pagar
30. Como financeiro, quero que uma compra recebida gere conta a pagar com parcelas e vencimentos, para não esquecer o fornecedor.
31. Como financeiro, quero criar conta avulsa (aluguel, luz, imposto) com categoria, vencimento e anexo.
32. Como financeiro, quero parcelar e definir recorrência mensal, para não redigitar.
33. Como financeiro, quero pagar uma conta total ou parcialmente informando método e data, para refletir o que saiu.
34. Como financeiro, quero cancelar uma conta com motivo; o pagamento nunca é apagado, só estornado.
35. Como financeiro, quero listar contas por situação (aberta, paga, atrasada) e vencimento, com totais.
36. Como dono, quero ser avisado de vencimentos próximos e atrasados, para pagar em dia.
37. Como dono, quero que despesas entrem no DRE por categoria, para ver o resultado real.
38. Como gerente, quero que quem edita a conta não possa pagá-la sem a permissão própria (separação de funções).
39. Como dono, quero que pagamentos acima do limite do operador exijam aprovação, para controlar saída de dinheiro.
40. Como financeiro, quero que cancelar a compra ou estorná-la reflita na conta a pagar, para os números não divergirem.

Equipe e comissões
41. Como gerente, quero cadastrar colaboradores (garçom e outros) com ou sem acesso ao sistema, vinculados a unidades.
42. Como gerente, quero desativar um colaborador sem perder o histórico.
43. Como dono, quero definir a regra simples de comissão (percentual) por organização ou unidade, com exceção por garçom.
44. Como dono, quero escolher a base de cálculo (com ou sem taxa de serviço e descontos), para refletir o combinado com a equipe.
45. Como garçom, quero que minha comissão seja calculada ao fechar a comanda, sem ninguém digitar.
46. Como dono, quero que cortesias e brindes não comissionem por padrão.
47. Como gerente, quero que cancelamentos e estornos revertam a comissão, para não pagar por venda desfeita.
48. Como gerente, quero ajustar o valor de uma comissão com motivo e excluir um lançamento, tudo auditado.
49. Como financeiro, quero pagar as comissões em aberto de um garçom (todas ou escolhidas), gerando o lançamento correspondente.
50. Como garçom, quero ver minhas vendas, ticket médio e comissão acumulada e paga por período, e só as minhas.
51. Como gerente, quero ver as estatísticas de todos os garçons.
52. Como dono, quero que a regra aplicada fique gravada em cada venda, para mudar a regra sem reescrever o passado.

Calendário
53. Como gerente, quero criar, editar e excluir eventos (show, jogo, manutenção, treinamento) com dia inteiro ou horário, cor e responsáveis.
54. Como gerente, quero eventos recorrentes (diário, semanal, mensal, anual) com fim por data ou quantidade.
55. Como gerente, quero pular, editar só uma, esta e as seguintes ou todas as ocorrências.
56. Como usuário, quero visões de dia, semana, mês e lista.
57. Como gerente, quero criar tarefas com caixa de conclusão, responsável e recorrência opcional; a vencida aparece como atrasada.
58. Como funcionário sem permissão de editar, quero marcar só as tarefas em que sou responsável.
59. Como financeiro, quero ver no calendário os vencimentos de contas a pagar (valor e situação), para planejar o caixa; só quem tem permissão financeira vê essa camada.
60. Como comprador, quero ver as entregas de compras agendadas, para receber a mercadoria.
61. Como usuário, quero ligar e desligar camadas e filtrar por unidade e responsável.
62. Como gerente, quero arrastar um evento próprio para reagendar; itens do sistema só mudam na tela de origem, com atalho para ela.
63. Como gerente, quero lembretes antes do evento pelos canais de aviso já existentes.

Usuários e perfis
64. Como dono, quero perfis padrão prontos (dono, gerente, caixa, garçom, estoquista, financeiro), para começar sem montar permissão uma a uma.
65. Como dono, quero que o perfil com usuários não possa ser excluído nem desativado, para ninguém ficar sem acesso.
66. Como dono, quero que o último acesso e o dispositivo do usuário apareçam, para identificar uso estranho.
67. Como dono, quero que um usuário não altere as próprias permissões e que o dono seja protegido, para evitar autopromoção.
68. Como dono, quero que perfis já criados recebam por escolha explícita as permissões novas das Fases 3 e 4, para ninguém ficar sem acesso à tela nova.
69. Como dono, quero modelos de permissão que travam a edição manual quando eu quiser padronizar.

Importação
70. Como dono, quero importar clientes por planilha com modelo para baixar, mapeamento de colunas, pré-visualização e confirmação, para não digitar a base.
71. Como dono, quero importar comissões em aberto por garçom, para não perder o que a casa deve à equipe.
72. Como dono, quero importar saldos pendentes (contas a pagar em aberto do sistema antigo), para não perder vencimentos na virada.
73. Como dono, quero ver linha a linha o que será criado, atualizado ou rejeitado e o motivo, e que nada seja gravado antes de confirmar.
74. Como dono, quero desfazer uma importação recém-feita inteira.
75. Como dono, quero que o arquivo seja verificado (tipo real, tamanho, fórmulas maliciosas), para que uma planilha ruim não comprometa a casa.

Conferência com o legado
76. Como dono, quero conferir os relatórios do sistema novo contra os do antigo para o mesmo período, para aprovar a virada com números iguais.
77. Como dono, quero a lista de diferenças com a causa de cada uma, para decidir se é erro ou melhoria.

## Implementation Decisions
- **Módulos novos**, cada um com Domain, Application, Infrastructure e Interface: `Financeiro` (conta a pagar, parcela, pagamento, categoria de despesa), `Equipe` (colaborador, regra de comissão, lançamento de comissão), `Calendario` (evento, ocorrência, tarefa) e `Relatorios` (leitura: relatórios, dashboard, resumo do dia, painel ao vivo). Todos entram em `modules.dependencies.json`; sem ciclos.
- **Relatórios é só leitura.** Consulta os demais módulos apenas por contratos públicos de Application ou por eventos; nunca lê tabela de outro módulo nem referencia Domain alheio. Relatórios pesados leem estruturas pré-agregadas por dia e unidade, alimentadas por eventos de domínio pelo outbox (ADR-003), para não degradar o salão. Dia fechado é imutável; correção posterior (estorno) aparece como lançamento do dia em que ocorre. *(proposta)*
- **Dependências *(proposta)*:** `Financeiro` -> `Compras`, `Caixa`; `Equipe` -> `Comandas`, `Pagamentos`, `Financeiro`; `Calendario` -> `Financeiro`, `Compras`, `Cardapio`; `Relatorios` -> `Comandas`, `Pagamentos`, `Caixa`, `Estoque`, `Compras`, `Cardapio`, `Financeiro`, `Equipe`. Nenhum módulo antigo passa a depender dos novos; a integração é por evento.
- **Conta a pagar:** a compra recebida emite evento; `Financeiro` o consome de forma idempotente (`IdempotentConsumer`) e cria a conta com parcelas. Pagar é total ou parcial e imutável; correção é estorno do pagamento. Dinheiro em centavos (`Money`). Vencimento é data civil da unidade; tempo em UTC via `IClock`. Estorno ou cancelamento da compra cancela ou reduz a conta sem apagar histórico.
- **Pagamento de conta** exige `conta_pagar:pagar` (com limite, decidido no handler de Application com valores do servidor) e passa pela unidade de trabalho com teto; quem edita não paga por padrão. Grava `IAuditLog` na mesma transação.
- **Contas a receber, contas financeiras, fluxo de caixa e transferências (F8.3 a F8.6) ficam fora**: o sistema antigo não os tem, e a paridade só exige contas a pagar. As tabelas não os impedem depois.
- **Categoria de despesa** simples, configurável, com um conjunto inicial (insumos, aluguel, energia, pessoal, impostos, outros). O DRE agrupa por ela.
- **DRE gerencial:** receita das vendas fechadas, CMV pelo custo congelado na venda, despesas pagas por categoria (regime de caixa para despesas, de competência para receita e CMV, deixado explícito na tela), resultado por período e unidade. *(proposta)*
- **Comissão:** a regra (percentual, base de cálculo, exceção por garçom, cortesia não comissiona) é configuração em camadas (ADR-013, `[SettingsCatalog]`). O fechamento da comanda emite evento; `Equipe` cria o lançamento de forma idempotente gravando a regra aplicada. Cancelamento ou estorno reverte o lançamento. Ajuste e exclusão exigem motivo e `comissao:ajustar` com limite. Pagar gera conta a pagar em `Financeiro` por contrato público.
- **Colaborador** é a pessoa; pode ter ou não usuário vinculado (Identidade). O atributo "garçom" da comanda passa a referenciar o colaborador. Dados do legado casam por nome com revisão manual (`08`, M2).
- **Calendário:** eventos e tarefas próprios; recorrência por regra com exceções materializadas só quando editadas; ocorrências calculadas na leitura dentro da janela pedida. Camadas do sistema (pagamentos, entregas) são projeções de leitura sobre contratos públicos e respeitam a permissão da camada. Exportação iCal fica fora (ver Fora de escopo). Sem notificações novas além do lembrete de evento pelo canal já existente.
- **Resumo do dia e painel ao vivo:** o resumo é gerado por job do background ao fechar o dia operacional e entregue pelos canais existentes (central in-app e e-mail), sem dado pessoal de cliente. O painel ao vivo usa o canal de tempo real existente e leitura pré-agregada, sem polling por cliente. *(proposta)*
- **Importação:** reaproveita o importador de planilha construído na Fase 3 (modelo, mapeamento salvo, pré-visualização, confirmação, execução assíncrona, desfazer, limites, proteção contra fórmula). Novas entidades: clientes, comissões em aberto, saldos pendentes (contas a pagar abertas). Chave natural: documento ou telefone para clientes; garçom + origem para comissões; fornecedor + documento + vencimento para contas.
- **Usuários e perfis:** a Fase 2 entregou o núcleo. Esta fatia fecha a lacuna medida contra `02c` seções 1 e 2 e `02d`: perfis padrão, proteção de perfil com usuários, último acesso e dispositivo, modelos que travam edição e distribuição das permissões novas aos perfis existentes por ação explícita do dono (nunca automática).
- **Permissões:** todas as rotas novas declaram `.RequireSession()` e `.RequirePermission(...)`; os nomes seguem `02d` (`financeiro:*`, `conta_pagar:*`, `equipe:*`, `comissao:*`, `relatorio:*`, `dashboard:*`, `calendario:*`, `importacao:*`). Permissões com limite e ações [A] respeitam o `IAuthorizationEngine`; código nunca ramifica por nome de perfil. Cada permissão nova entra nos catálogos de permissão e de auditoria no mesmo ticket que a usa (lição do F4-0209).
- **Contrato:** toda rota nova tem `.WithName(...)` e resposta tipada; regenerar `openapi.json` e o cliente TypeScript no mesmo ticket. Telas seguem só o protótipo `index.html` (modos `#m=mobile` e `#m=web`).
- **Migrações:** novas, em SQL, com RLS por organização desde a criação (ADR-002); nenhuma migração aplicada é editada.
- **Front:** `app` ganha as telas de relatórios, dashboard, financeiro, equipe, calendário e painel ao vivo, dentro do orçamento de bundle (carregamento sob demanda por tela; elevar o orçamento só com aprovação do dono). Mobile para o painel ao vivo e o resumo; web para relatórios e financeiro.
- **Conferência com o legado (critério de saída):** um comando de verificação carrega uma planilha exportada do sistema antigo (dados reais da Matchpoint, anonimizados) e compara, por relatório, os totais do mesmo período. A diferença aceita é zero; qualquer diferença vira uma linha com causa. Depende de o dono entregar a exportação (ver Out of Scope).

## Testing Decisions
- **Um seam principal:** a rota HTTP autenticada de ponta a ponta contra PostgreSQL real (padrão de `DoisTenantsEndpointsTests` e dos `*EndpointsDatabase`), incluindo permitido, negado e outra organização. É o mais alto possível e já existe; não se criam seams novos. Regras puras de domínio (parcelamento, recorrência, base de comissão) são testadas direto com testes unitários e FsCheck onde há propriedade (soma das parcelas igual ao total; recorrência determinística).
- **Um bom teste** verifica comportamento externo observável (resposta, saldo, estado após o evento), nunca a implementação. Para valores, comparar centavos exatos.
- **Eventos entre módulos** são provados pelo caminho real do outbox (compra recebida cria conta; comanda fechada cria comissão), incluindo reentrega duplicada (idempotência) e reversão.
- **Relatórios:** cada relatório nominal tem um teste que monta um dia conhecido (comandas, cortesias, perdas, caixa) e confere os totais; dia fechado não muda após estorno posterior; permissão de custo oculta CMV; exportação é auditada.
- **Concorrência:** pagar a mesma conta duas vezes ao mesmo tempo grava um só pagamento; limite cumulativo de pagamento respeita o teto (padrão do teste de limite cumulativo).
- **Isolamento:** toda tabela nova entra nos testes de arquitetura de RLS e de isolamento entre tenants.
- **Front:** testes de componente e de estado das telas, axe nos fluxos novos, e e2e só do caminho crítico (abrir relatório, pagar conta); a suíte completa e o e2e rodam no CI (ver `poucos-ci`).
- **Prior art:** `tests/Isolation`, `tests/Outbox`, `tests/Authorization` (limite cumulativo), `tests/Organizacao` (configuração em camadas), `DoisTenantsEndpointsTests`, testes da fatia de estoque (estoque e compras, importação por planilha).

## Out of Scope
Contas a receber, fiado, repasse de operadora, contas financeiras, fluxo de caixa e extrato bancário (F8.3 a F8.6); DRE comparativo avançado e engenharia de cardápio (F10 além da lista nominal); relatórios agendados; compartilhamento de calendário, convites com confirmação, exportação e assinatura iCal, sugestões de impacto; comissão por produto, meta ou rateio; folha de pagamento; alerta de margem, controle de chope, painel de exceções, documentos e vencimentos, rentabilidade por evento e pedido ao fornecedor (F18.3 a F18.8); WhatsApp; Control Tower e cobrança (Fase 6); cozinha e fiscal; assistente de IA; migração real e piloto (Fase 5); mudar o comportamento dos módulos já entregues.

## Further Notes
- **Decisões do dono pendentes (o assistente assumiu o padrão):** regime do DRE (caixa para despesa, competência para receita); base padrão da comissão (sem taxa de serviço, cortesia não comissiona); resumo do dia por e-mail e central, sem WhatsApp; clientes não entram em relatórios com dado pessoal.
- **Depende do dono:** entregar a exportação do sistema antigo (tenant 4, Matchpoint, 6 dias de vendas) e confirmar o garçom de cada venda; sem isso a conferência do critério de saída fica parcial. Ver `08`.
- **Fechamento da Fase 3 (F4-0210)** segue aberto e não bloqueia esta fatia; relatórios de estoque só usam o que já existe.
- **Ordem sugerida:** primeiro os dados e eventos (contas a pagar, colaboradores e comissões, pré-agregados), depois relatórios e dashboard sobre eles, depois calendário, usuários e importação, e por último resumo, painel ao vivo e a conferência com o legado.
- Poucos pushes: juntar tickets e um CI por lote (ver `poucos-ci`).
