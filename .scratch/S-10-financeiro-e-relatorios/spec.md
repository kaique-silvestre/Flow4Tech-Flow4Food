# Financeiro e relatórios completos (Fase 7)

Fatia: S-10
Aberta: 2026-12-24
Fechada: em andamento
Tickets: F4-0296..F4-0321

Status: ready-for-agent (decisões do dono aprovadas em 2026-12-24). Itens *(proposta)* foram decididos pelo assistente e valem até o dono vetar. Origem: R10 de `06-roadmap.md`; F8.3 a F8.9, F10 (engenharia de cardápio, CMV teórico × real), F15 e F17 de `02-features.md`; RNF1 (ciclo de vida dos dados, metas de relatório) de `02b`; §6 e §10 de `02c`; §Financeiro, §Relatórios, §Calendário e §Importação de `02d`; §Financeiro, §Rotinas e §Segurança de `02f`; telas `#screen=financeiro&ntab=visao|pagar|receber|contas|dre|cat`, `#screen=relatorios&rtab=...|custos` e `#screen=calendario` do protótipo `prototipos/index.html`. Spec: F4-0296.

## Problem Statement
O dono já vende, controla estoque, paga contas e vê os relatórios nominais do sistema antigo (Fases 2 a 4). Mas o dinheiro só é visto pela metade: o sistema sabe o que sai (contas a pagar) e o que entra no caixa do turno, mas não sabe **onde está o dinheiro** (caixa, banco, carteira da maquininha), quanto a operadora ainda vai repassar e quando, quanto os clientes devem no fiado e desde quando, nem como fica o saldo nas próximas semanas. O DRE existe, mas mistura regimes sem dizer, agrupa por uma lista plana de categorias e não separa taxas de cartão nem comissões. O CMV é só o teórico da ficha; o dono não sabe quanto se perde de verdade entre o que a ficha prevê e o que o inventário mostra, nem quais pratos são estrela e quais dão prejuízo. O calendário não manda lembrete de verdade nem aparece no Google Agenda. A importação cobre só parte dos cadastros e roda síncrona. Ao fim do mês o contador pede arquivos que hoje são montados na mão. E todos os dados ficam para sempre no banco principal, sem backup em produção, crescendo sem plano: relatório de 12 meses vai ficar lento e um cliente grande vai encarecer o banco de todos.

## Solution
O financeiro ganha **contas financeiras** (caixa de cada unidade, conta bancária, carteira de operadora) com saldo derivado de **lançamentos imutáveis**; pagar uma conta, receber um repasse, fechar um turno e transferir entre contas viram lançamentos. As vendas por cartão e vale geram **contas a receber** de repasse com a taxa e o prazo do método; o fiado aparece como conta a receber com vencimento e atraso; a baixa concilia o valor recebido com o previsto. Um **plano de contas** de dois níveis (grupo do DRE e categoria) classifica receitas e despesas, com a unidade como centro de custo. O **fluxo de caixa** mostra o realizado e o projetado por vencimento; o **DRE gerencial** passa a seguir o plano de contas, compara períodos e unidades e diz o regime na tela. Os **alertas** financeiros chegam por uma central de avisos mínima e por e-mail. Nos relatórios entram **engenharia de cardápio** (popularidade × margem) e **CMV teórico × real** por insumo entre duas contagens. O **calendário** fica completo: lembretes entregues, camadas novas, compartilhamento, notificações no calendário e **assinatura iCal** somente leitura. A **importação e exportação em massa** cobre todas as entidades de F17, com mapeamento livre salvo, execução assíncrona e exportação de qualquer lista. O dono baixa o **pacote do contador** do mês (arquivo compactado com os arquivos do período). Por fim, o **ciclo de vida dos dados**: agregados mensais para períodos longos, **arquivamento frio** por organização e mês (compactado, criptografado, verificado) antes de remover do banco, e **restauração** da camada fria sob pedido, com prazos por categoria e por plano.

## User Stories
Contas financeiras e lançamentos
1. Como financeiro, quero cadastrar contas financeiras (caixa da unidade, conta bancária, carteira de operadora), para saber onde está cada real.
2. Como financeiro, quero informar o saldo inicial de cada conta numa data, para começar a usar sem lançar o passado.
3. Como financeiro, quero ver o saldo de cada conta derivado dos lançamentos, nunca digitado, para confiar no número.
4. Como financeiro, quero o extrato de uma conta por período, com saldo após cada lançamento, para conferir com o banco.
5. Como financeiro, quero que pagar uma conta a pagar exija escolher de qual conta financeira saiu o dinheiro, para o saldo bater.
6. Como financeiro, quero que o estorno de um pagamento gere o lançamento inverso, nunca apague o original, para manter o histórico.
7. Como financeiro, quero transferir entre contas (depósito da sangria no banco, saque) com motivo, até o meu limite, para refletir o movimento real.
8. Como dono, quero que transferência acima do limite do perfil seja recusada no servidor com a razão, para separar funções.
9. Como financeiro, quero lançar uma entrada ou saída avulsa (tarifa bancária, rendimento, ajuste) com categoria e motivo, para o saldo bater com o extrato.
10. Como gerente, quero que o fechamento do turno de caixa lance o dinheiro conferido na conta caixa da unidade, para não redigitar.
11. Como financeiro, quero desativar uma conta financeira sem apagar seu histórico, para encerrar uma conta bancária.
12. Como financeiro, quero que só as contas da unidade (e as da organização) apareçam para quem só vê aquela unidade, para respeitar o escopo.

Contas a receber
13. Como financeiro, quero que toda venda paga com cartão ou vale gere uma conta a receber da operadora com valor bruto, taxa, valor líquido e data prevista de repasse, para saber quanto e quando vai entrar.
14. Como dono, quero configurar por método de pagamento a operadora, a taxa (percentual e fixa) e o prazo de repasse (D+N, em dias corridos ou úteis), para o previsto ser realista.
15. Como financeiro, quero agrupar os recebíveis de uma operadora por data prevista, para conferir com o extrato da maquininha.
16. Como financeiro, quero dar baixa num repasse informando valor e data recebidos e a conta de destino, e que a diferença entre previsto e recebido vire lançamento de ajuste classificado, para conciliar.
17. Como financeiro, quero que o estorno de uma venda por cartão cancele ou abata o recebível ainda não repassado, para não esperar dinheiro que não vem.
18. Como financeiro, quero ver o fiado de cada cliente como conta a receber, com data da compra, vencimento e atraso, para cobrar.
19. Como dono, quero definir o prazo padrão do fiado (por organização, com exceção por cliente), para saber quando ele vence.
20. Como financeiro, quero que a quitação de fiado já existente lance a entrada na conta financeira do método usado, para o saldo bater.
21. Como financeiro, quero lançar uma conta a receber avulsa (evento fechado, voucher corporativo, aluguel de espaço) com vencimento e categoria de receita, para não esquecer.
22. Como financeiro, quero listar contas a receber por situação (prevista, recebida, atrasada, cancelada), origem e vencimento, com totais, para priorizar.

Plano de contas e centros de custo
23. Como financeiro, quero um plano de contas de dois níveis (grupo do DRE e categoria), separado em receitas e despesas, para o DRE sair organizado.
24. Como financeiro, quero começar com um plano padrão para restaurante e poder renomear, criar, desativar e mover categorias, para adaptar à casa.
25. Como financeiro, quero que as categorias de despesa já usadas nas contas a pagar migrem para o plano novo sem perder o histórico, para o DRE antigo continuar batendo.
26. Como financeiro, quero que categoria usada não possa ser apagada, só desativada, para não deixar lançamento órfão.
27. Como financeiro, quero que a unidade seja o centro de custo de toda conta e lançamento, e que despesa da organização possa ser rateada entre unidades por percentual, para o DRE por unidade ser justo.

Fluxo de caixa
28. Como dono, quero o fluxo de caixa por semana e por mês: realizado (lançamentos) e projetado (contas a pagar e a receber abertas por vencimento), com saldo inicial e final, para ver se vai faltar dinheiro.
29. Como dono, quero filtrar o fluxo por unidade e por conta financeira, para ver cada caixa.
30. Como dono, quero ver o dia em que o saldo projetado fica negativo destacado, com palavra e ícone, para agir antes.
31. Como financeiro, quero abrir a origem de cada linha do fluxo (conta, recebível, transferência), para conferir.

DRE gerencial
32. Como dono, quero o DRE pelo plano de contas: receita bruta, deduções (descontos, cortesias, taxas de cartão), receita líquida, CMV, margem de contribuição, despesas por grupo, resultado operacional, para saber se a casa dá lucro.
33. Como dono, quero escolher o regime das despesas (caixa ou competência) na tela, com o regime escrito no cabeçalho, para não confundir com o contador.
34. Como dono, quero comparar o período com o anterior e com o mesmo período do ano passado, com variação em valor e percentual, para ver tendência.
35. Como dono de rede, quero o DRE por unidade lado a lado e consolidado, para comparar casas.
36. Como dono, quero que comissões pagas e taxas de operadora apareçam nas linhas certas do DRE, para a margem ser real.
37. Como financeiro, quero abrir qualquer linha do DRE e ver os lançamentos que a compõem, para auditar o número.
38. Como pessoa sem `financeiro:ver-dre`, não quero ver o DRE nem seus valores pelo servidor.

Alertas e central de avisos
39. Como financeiro, quero ser avisado de conta a pagar que vence em N dias, vence hoje e está atrasada, pelos canais do catálogo, para pagar em dia.
40. Como gerente, quero ser avisado de fiado vencido, para cobrar o cliente.
41. Como financeiro, quero ser avisado de repasse de operadora atrasado (previsto e não baixado), para reclamar com a operadora.
42. Como pessoa da casa, quero uma central (sino) com Ações e Avisos, contador e marcar como lido, para não perder aviso.
43. Como pessoa da casa, quero que a Ação resolvida em outro lugar suma sozinha (conta paga some de "vence hoje"), para a lista não mentir.
44. Como pessoa sem permissão de resolver, não quero receber a Ação, no máximo o Aviso, para não ser cobrado do que não posso fazer.
45. Como gestão, quero ajustar quem recebe cada tipo de aviso por perfil, com os obrigatórios travados, para dosar o barulho.
46. Como dono, quero que e-mail de aviso não traga dado sensível (valor, nome de cliente), para não vazar por e-mail.

Relatórios avançados
47. Como dono, quero a engenharia de cardápio: matriz popularidade × margem por produto (estrela, vaca leiteira, abacaxi, cão) no período, com sugestão de ação, para decidir preço e cardápio.
48. Como dono, quero que produto sem ficha apareça à parte na engenharia de cardápio, sem margem inventada, para saber o que falta cadastrar.
49. Como gerente, quero o CMV teórico × real por insumo entre duas contagens aprovadas: teórico pelas fichas das vendas, real por saldo inicial + entradas − saldo contado, diferença em quantidade e valor, para achar desperdício, furto ou ficha errada.
50. Como gerente, quero que perdas e consumo interno registrados apareçam separados da diferença não explicada, para não acusar quem registrou a perda.
51. Como dono, quero o CMV teórico × real resumido por categoria de insumo e por unidade, para ver onde dói mais.
52. Como dono, quero relatórios de 12 meses (vendas, DRE, CMV, fluxo) que respondam dentro da meta, ou sejam preparados em segundo plano com aviso quando prontos, para não ficar esperando.
53. Como dono, quero comparar unidade contra unidade nos relatórios de vendas e DRE, para redes.
54. Como pessoa sem permissão de custo, não quero ver margem, CMV nem a matriz de engenharia de cardápio.

Pacote do contador
55. Como dono, quero baixar o pacote do contador de um mês: um arquivo compactado com vendas por dia e método, recebimentos e repasses, contas pagas e a pagar, contas a receber, extratos das contas financeiras, DRE, CMV, notas de compra (XML originais) e um índice, para mandar ao contador sem montar na mão.
56. Como dono, quero escolher as unidades do pacote, para mandar cada CNPJ ao seu contador.
57. Como dono, quero que o pacote seja gerado em segundo plano e eu seja avisado quando pronto, com link que expira, para não travar a tela.
58. Como dono, quero que todo pacote baixado fique na auditoria e que exportação em volume incomum me avise, para saber quem tirou os dados.
59. Como contador, quero arquivos em formato aberto que abram no Excel com acento e centavos certos, para importar no meu sistema.

Calendário completo
60. Como pessoa da casa, quero receber o lembrete do evento ou tarefa na central e por e-mail, mesmo sem a tela aberta, para não esquecer.
61. Como gerente, quero as camadas novas: contas a receber, promoções vigentes, caixa (aberturas e fechamentos previstos) e assinatura (vencimento, para o dono), cada uma com sua permissão.
62. Como gestão, quero escolher por tipo de aviso se ele aparece no calendário, para ver vencimentos e entregas como marcadores.
63. Como gerente, quero convidar responsáveis e, se quiser, pedir confirmação de presença, para saber quem vem.
64. Como gerente, quero definir a visibilidade de cada item (pessoal, unidade, organização) e ver itens de outros só com permissão, para o calendário pessoal não virar público.
65. Como pessoa da casa, quero arrastar um evento próprio para reagendar (série, esta ocorrência, esta e as seguintes), para mudar rápido; itens do sistema só pela tela de origem.
66. Como dono, quero assinar o calendário no Google Agenda por um endereço iCal secreto, somente leitura, para ver a agenda da casa no celular.
67. Como dono, quero revogar e gerar de novo o endereço iCal, e que cada criação fique auditada, para cortar acesso de quem saiu.
68. Como plataforma, quero que o endereço iCal só traga o que a pessoa dona do endereço pode ver hoje (permissão relida a cada acesso) e sem valor sensível, para o link vazado não expor dinheiro.

Importação e exportação em massa
69. Como implantador, quero importar todas as entidades de F17 (produtos e categorias, insumos, fichas, fornecedores, clientes, mesas, métodos de pagamento, saldos iniciais de estoque), para colocar um cliente no ar rápido.
70. Como implantador, quero enviar uma planilha livre, mapear as colunas e ter o mapeamento salvo para a próxima vez, para migrar de outro sistema.
71. Como implantador, quero escolher o modo (só criar, criar e atualizar, só atualizar) pela chave natural, para corrigir em massa.
72. Como implantador, quero que importação grande rode em segundo plano com progresso e relatório de erros para baixar, para não perder o trabalho se a tela fechar.
73. Como implantador, quero desfazer uma importação recente inteira, para corrigir um arquivo errado.
74. Como gestão, quero exportar qualquer lista (com os filtros aplicados) em CSV e Excel, com permissão e auditoria, para trabalhar fora do sistema.
75. Como plataforma, quero que exportação e importação neutralizem fórmulas (injeção de planilha), confiram o tipo real do arquivo e respeitem limite de tamanho, para não virar porta de ataque.

Ciclo de vida dos dados
76. Como plataforma, quero agregados mensais por unidade (vendas, produtos, métodos, CMV, despesas, entradas e saídas de estoque) gerados ao fechar o mês, para relatório longo não ler linha a linha.
77. Como plataforma, quero que uma rotina mensal arquive, por organização e mês, os dados operacionais mais antigos que o prazo quente, em arquivo compactado, criptografado e com verificação de integridade, na camada fria, e só então remova do banco, para o banco não crescer sem fim.
78. Como plataforma, quero que nada seja removido do banco sem antes ler de volta o arquivo frio e conferir contagem e hash, para nunca perder dado (produção não tem backup).
79. Como dono, quero ser avisado antes do arquivamento do meu mês antigo, com prazo para exportar, para não ser pego de surpresa.
80. Como dono, quero que os relatórios de período arquivado continuem respondendo pelos agregados e que o detalhe antigo seja pedido e preparado em segundo plano, para ainda consultar o passado.
81. Como suporte, quero restaurar um mês arquivado de uma organização para o banco (sob pedido, auditado), com verificação de integridade, para atender fiscalização ou disputa.
82. Como plataforma, quero prazos por categoria (financeiro e fiscal, vendas operacionais, auditoria, notificações, log técnico, anexos) e o prazo quente definido pelo plano, para cumprir a lei sem pagar banco à toa.
83. Como plataforma, quero que a exclusão definitiva, no fim da retenção legal, seja registrada (o quê, quando, regra) e irreversível, e que dado pessoal de cliente seja anonimizado mantendo o valor contábil, para cumprir a LGPD.
84. Como plataforma, quero que a trilha de auditoria tenha cópia fria imutável e retenção própria mais longa, sem quebrar a verificação da cadeia, para provar o passado.
85. Como plataforma, quero que o arquivamento de uma organização nunca degrade o salão das outras (rotina fora do horário, em lotes, uma organização por vez), para não haver vizinho barulhento.

## Implementation Decisions
Reaproveitamento (parte do que existe; nada é refeito)
- **Contas a pagar** (`Financeiro`, ADR-026), **DRE** (`Relatorios`, `DreAsync`), **base de leitura** (ADR-025: tabelas pré-agregadas por dia e unidade, reconstrução pelo outbox), **fiado** (`Pagamentos`, ADR-021), **fichas, movimentos valorizados, baixas e contagens** (`Estoque`, ADR-023), **calendário** (`Calendario`: itens, recorrência, exceções, lembretes puxados, camadas pagamentos e entregas), **motor de importação** (`MotorDeImportacaoDeCadastros`: modelo, prévia, aplicação idempotente, desfazer; CSV e XLSX), **exportação CSV** (`CsvDeRelatorio`), **porta de e-mail** (`IEnviadorDeEmail`), **outbox e jobs** (`IBackgroundJobs`, ADR-003), **ferramenta de carga** (`backend/tools/Carga`) e o **resumo do dia** como modelo de geração em segundo plano com entrega.

Financeiro
- **Contas financeiras e lançamentos** em `Financeiro`: `contas_financeiras` (tipo caixa|banco|operadora, unidade ou organização, ativa) e `lancamentos_financeiros` append-only (partida única, valor com sinal em centavos, data de competência e data do caixa, conta, categoria do plano, unidade centro de custo, origem tipada com id e chave de idempotência única por organização). Saldo materializado por conta mudado na mesma transação, travado `FOR UPDATE`, com a mesma conferência do estoque (soma × saldo). O modelo comporta partida dobrada depois sem reescrever (origem e contrapartida guardadas). *(proposta)*
- **Pagamento de conta a pagar** passa a exigir a conta financeira; o lançamento sai na mesma unidade de trabalho do pagamento (ordem de travas: conta a pagar, saldo da conta financeira, teto do limite, auditoria). Pagamentos anteriores à fatia ficam sem conta (lançamento histórico só no DRE, não no saldo); o saldo inicial cobre o passado.
- **Transferência** é um par de lançamentos com o mesmo id de grupo; `conta-financeira:transferir` com limite `[L]` decidido no handler com valores do servidor (padrão do limite cumulativo, ADR-006). Travas das duas contas em ordem de id.
- **Turno de caixa → lançamento**: o fechamento do turno (`caixa.turno-fechado`, já publicado) é consumido por `Financeiro` (aresta nova `Financeiro -> Caixa`, contrato de Application), idempotente, lançando o dinheiro conferido na conta caixa da unidade; sangria vira transferência quando o destino for informado. *(proposta)*
- **Contas a receber** em `Financeiro`: `contas_receber` (origem repasse|fiado|avulsa, bruto, taxa, líquido, previsto em, situação), `contas_receber_baixas` append-only. Repasse nasce do consumidor de `pagamento.registrado` (cartão e vale) e é abatido por `pagamento.estornado` (aresta `Financeiro -> Pagamentos`). Fiado continua morando em `Pagamentos` (ADR-021): `Financeiro` lê por contrato (`IConsultaDeFiado`) e o vencimento do fiado passa a ser gravado em `Pagamentos` (prazo padrão em configuração em camadas, ADR-013). A quitação de fiado publica evento que vira lançamento.
- **Métodos de pagamento** ganham operadora, taxa percentual em pontos-base, taxa fixa em centavos e prazo D+N (dias corridos ou úteis); taxa vale para a venda no momento do registro (congelada no recebível). Configuração do método em `Pagamentos`; o cálculo do líquido e do vencimento é regra pura em `Financeiro.Domain` (arredondamento meio para longe do zero, uma vez). Dias úteis sem feriado nacional na primeira versão *(proposta)*.
- **Conciliação**: baixa com valor e data recebidos; diferença gera lançamento de ajuste em categoria do plano ("Taxas de cartão" ou "Ajustes de repasse"). Importação de extrato bancário fica fora (F8.4 diz fase tardia).
- **Plano de contas**: substitui `categorias_despesa` sem apagá-la: migração nova cria `plano_contas` (tipo receita|despesa, grupo do DRE fixo pelo sistema, categoria editável) e copia as categorias existentes para o grupo correspondente, mantendo o id, para que contas e DRE antigos continuem batendo. Grupos do DRE são fixos (código); categorias são dado.
- **Centro de custo = unidade** (protótipo). Rateio de despesa da organização entre unidades por percentual, guardado na conta e aplicado no DRE por unidade (somatório exato em centavos, resto às primeiras unidades).
- **Fluxo de caixa**: consulta em `Relatorios` (ou `Financeiro`, se ficar só com dados dele) sobre lançamentos (realizado) e contas abertas (projetado), por semana ou mês; saldo inicial = saldo das contas na data. Leitura somente leitura com limite de 15 s, como a base de leitura.
- **DRE**: evolui `DreAsync` (não reescreve) para agrupar pelo plano de contas, aceitar regime de despesa caixa|competência por parâmetro, comparar com período anterior e ano anterior, por unidade e consolidado, e abrir a composição da linha. Deduções: descontos, cortesias (já agregados), taxas de operadora (dos recebíveis). Comissões pagas entram como despesa de pessoal (já são contas a pagar).
- **Alertas e central de avisos (núcleo mínimo de F13)**: não existe módulo de notificações. Esta fatia cria o núcleo: `notificacoes` por pessoa (tipo, área, gravidade, Ação|Aviso, chave de deduplicação para disparar na transição, link de destino, resolvida/lida), resolução por evento (conta paga resolve "vence hoje"), destinatários pela permissão de agir e escopo de unidade, ajuste por perfil (`notificacao:destinatarios-definir`), canais: central in-app (SSE já usado pelo estoque) e e-mail pela porta existente, sem dado sensível. Push e WhatsApp ficam fora. Os avisos desta fatia: os de §Financeiro de `02f` (exceto orçamento I9), evento do calendário próximo, pacote do contador pronto, relatório longo pronto, arquivamento próximo, exportação em volume incomum. Onde morar *(proposta)*: módulo novo `Notificacoes` sem dependência de outros módulos, alimentado por eventos e por uma porta `IAvisos` em Application.

Relatórios
- **Engenharia de cardápio**: sobre `relatorio_itens_vendidos` (quantidade, receita, custo congelado). Popularidade pela regra clássica (participação ≥ 70% da média 1/N); margem pela margem de contribuição unitária média ponderada. Produto sem custo completo fica fora da matriz numa lista "sem ficha". Regra pura em `Relatorios.Domain`, exige `relatorio:ver-custos`.
- **CMV teórico × real**: por insumo e unidade entre duas contagens aprovadas (ou contagem e hoje). Teórico = saídas de venda, cortesia e brinde valorizadas no período (`item_consumos`/movimentos); real = saldo valorizado na contagem inicial + entradas − saldo contado final; perdas e consumo interno (baixas) em coluna própria; diferença não explicada = real − teórico − perdas. Lê por contrato de `Estoque` (aresta existente `Relatorios -> Estoque`). Insumo sem contagem nas duas pontas aparece como "sem contagem", sem número.
- **Agregados mensais**: tabelas mensais na base de leitura (vendas por unidade, produto, método; CMV; despesas por categoria; entradas e saídas de estoque por insumo), geradas por job no fechamento do mês e reconstruíveis a partir das diárias. Relatório com período > 62 dias lê meses fechados dos mensais e as pontas dos diários *(proposta)*. O limite de 366 dias continua; acima disso só pelos mensais.
- **Relatório longo assíncrono**: quando a estimativa passa da meta, a rota responde 202 com um pedido; o job prepara o resultado (guardado com expiração) e avisa pela central. Mesmo padrão serve ao pacote do contador e ao detalhe de mês arquivado.
- **Comparativos** unidade × unidade e período × período nos relatórios de vendas e no DRE, exigindo `relatorio:ver-todas-unidades` para mais de uma unidade.

Pacote do contador e exportação
- **Pacote do contador**: job em segundo plano que gera um ZIP por mês e unidades escolhidas, com CSVs (UTF-8 com BOM, separador `;`, centavos como decimal com vírgula), os XMLs originais de NF-e do período (de `IArquivosDeNota`), um `LEIAME` e um índice com hash SHA-256 de cada arquivo. Guardado com expiração (padrão 7 dias), baixado por rota autenticada, auditado (`financeiro:exportar`). Conteúdo final na decisão do dono 4.
- **Escrita de XLSX**: hoje só há leitor. Exportar "Excel" exige escritor; *(proposta)* escritor mínimo próprio (XLSX é ZIP + XML; uma planilha, texto e número, sem fórmula), para não trazer pacote novo; se o custo crescer, ADR para um pacote fixado.
- **Injeção de planilha**: toda célula exportada que comece com `=`, `+`, `-`, `@`, tab ou CR é prefixada com apóstrofo, em CSV e XLSX (regra pura compartilhada).

Calendário
- **Lembrete entregue**: hoje o lembrete é puxado pelo cliente. Passa a ser empurrado por job (`IBackgroundJobs`) para a central e e-mail, idempotente por ocorrência e pessoa (reaproveita `calendario_lembretes`).
- **Camadas novas** como projeções de leitura sobre contratos públicos: contas a receber (`Financeiro`), promoções (`Cardapio`, aresta nova), caixa (`Caixa`, aresta nova), assinatura (porta da plataforma já lida pela sessão). Cada camada com sua permissão.
- **Notificações no calendário**: por tipo de aviso, chave "mostrar no calendário" (organização); avisos com data viram marcadores da camada "avisos".
- **Visibilidade e convites**: item ganha visibilidade pessoal|unidade|organização; responsáveis com confirmação opcional (aceito|recusado|sem resposta).
- **Reagendar arrastando**: a rota de edição existente com escopo de série; o front só envia o novo início.
- **iCal**: endereço por pessoa com token aleatório de 256 bits guardado como hash, revogável, rota pública sem sessão mas sem organização no endereço; o servidor acha a pessoa pelo hash (função `SECURITY DEFINER` mínima, padrão ADR-005), relê as permissões atuais da pessoa a cada acesso e devolve um `.ics` (RFC 5545) da janela −30/+180 dias, sem valores nem nomes de clientes. Taxa limitada por token. Criar e revogar auditados (`calendario:exportar-ical`). Conta desativada ou suspensão da organização → resposta vazia genérica.
- **Permissões do calendário**: as existentes (`calendario:ver`, `calendario:gerenciar`, `calendario:concluir-tarefa`) ficam; entram as de `02d` que são novas: `calendario:ver-de-outros`, `calendario:ver-recebiveis`, `calendario:ver-promocoes`, `calendario:configurar-camadas`, `calendario:configurar-notificacoes`, `calendario:compartilhar`, `calendario:exportar-ical`. *(proposta: não quebrar `gerenciar` em criar/editar/excluir agora)*

Importação e exportação em massa
- **Medir a lacuna primeiro** (ticket de prefactor): o motor genérico está em `Cardapio`; cardápio e estoque têm importadores próprios. *(proposta)* mover o motor para um lugar neutro sem regra de negócio (`Infrastructure` técnica ou Kernel mínimo de contrato) e fazer cardápio e estoque usarem o motor, sem mudar comportamento, antes de acrescentar entidades.
- **Entidades novas**: fornecedores, mesas, métodos de pagamento personalizados, saldos iniciais de estoque (as demais já existem). Chaves naturais de F17.
- **Mapeamento livre salvo** por organização e entidade (nome da coluna → campo). **Modos** criar|criar-e-atualizar|só-atualizar. **Assíncrono** acima de N linhas *(proposta: 500)* pelo outbox/jobs, com progresso consultável e relatório de erros CSV para baixar; abaixo disso segue síncrono como hoje.
- **Exportação de lista**: rota genérica por lista com os mesmos filtros da tela, CSV e XLSX, `exportacao:executar` auditada; volume acima do limiar dispara o aviso crítico ao dono.
- Permissões `02d` novas: `importacao:executar`, `importacao:ver-historico`, `importacao:desfazer`, `importacao:modelos-baixar`, `exportacao:executar`. As permissões por módulo já existentes (`cardapio:importar`, `ficha:importar`, `conta-pagar:importar`, ...) continuam valendo; *(proposta)* a rota pede a do módulo **e** a nova não é criada em duplicidade: o catálogo novo só cobre o que não tem permissão própria.

Ciclo de vida dos dados
- **Camada fria**: porta `IArmazenamentoFrio` (gravar, ler, listar, apagar por chave) com implementação S3-compatível (provedor na decisão do dono 5) e implementação em disco para dev e testes. Credencial só por variável de ambiente.
- **Arquivo**: por organização, categoria e mês; JSON Lines por tabela, compactado (gzip) e criptografado (AES-256-GCM com chave por organização derivada de uma chave mestra em variável de ambiente; envelope com versão da chave); manifesto com contagem de linhas, intervalo de ids e SHA-256 do texto puro e do cifrado.
- **Rotina mensal** (job, uma organização por vez, fora do horário de pico da unidade, em lotes): (1) garante os agregados mensais; (2) exporta; (3) **lê de volta e confere** contagem e hash; (4) grava o registro do arquivamento (`arquivamentos`: organização, categoria, mês, chave, manifesto, estado); (5) apaga as linhas em lotes, filhos antes dos pais, sob RLS da organização; (6) audita. Falha em qualquer passo para antes de apagar.
- **Tabelas arquivadas na primeira versão** *(proposta)*: comandas e filhos (rodadas, itens, consumos, pagamentos), movimentos de estoque, `outbox_eventos` já consumidos, notificações, lembretes entregues. Saldos materializados, cadastros, contas financeiras, contas a pagar/receber abertas e agregados nunca são arquivados. Financeiro fechado (lançamentos, contas pagas) arquiva depois do prazo da categoria financeira.
- **Particionamento**: *(proposta)* não particionar nesta fatia. Com RLS por linha e apagamento por organização e mês em lotes por índice, o custo é aceitável na escala atual; particionar por mês exige recriar as tabelas grandes (migração pesada sem backup). Fica registrado em ADR novo, com o gatilho para particionar (tamanho da maior tabela ou tempo do apagamento acima de um limiar medido pela carga).
- **Reconstrução dos relatórios** (ADR-025) passa a valer só para meses quentes: meses arquivados ficam com agregados congelados e marcados; a reconstrução recusa apagar agregados de mês arquivado.
- **Restauração**: pedido auditado (suporte da plataforma ou dono, decisão 6), job lê o arquivo, confere hash e reinsere as linhas com os mesmos ids sob RLS da organização, marca o mês como restaurado com prazo (padrão 30 dias) e depois a rotina arquiva de novo (sem gerar arquivo novo se nada mudou). Restaurar é idempotente.
- **Auditoria**: cópia fria mensal imutável da trilha (com o hash da última linha do mês como âncora); a trilha **não** é apagada nesta fatia (retenção própria longa). O verificador continua lendo do banco.
- **Prazos** por categoria em configuração da plataforma (`Plataforma`, parâmetros globais), prazo quente sobrescrito pelo plano; aviso prévio ao dono N dias antes (padrão 15). Exclusão definitiva e anonimização no fim da retenção legal: job que registra cada exclusão (`exclusoes_definitivas`) e não tem desfazer; dado pessoal de cliente anonimizado pelo caminho já existente (ADR-017).

Transversal
- **Arestas novas** em `modules.dependencies.json`: `Financeiro -> Caixa, Pagamentos` (e `Estoque` só se o CMV real morar em `Financeiro`); `Calendario -> Cardapio, Caixa, Pagamentos` conforme as camadas; `Relatorios` já cobre o resto. Nenhum ciclo: `Pagamentos` não passa a conhecer `Financeiro` (o recebível nasce do evento).
- **Permissões novas** (código usa kebab-case): `financeiro:ver`, `financeiro:exportar`, `conta-receber:ver`, `conta-receber:baixar` [A], `conta-receber:criar`, `conta-financeira:ver`, `conta-financeira:gerenciar` [A], `conta-financeira:transferir` [A][L], `conta-financeira:lancar` [A], `relatorio:ver-financeiro`, `notificacao:destinatarios-definir`, as do calendário e de importação acima, e `dados:restaurar-arquivo` [A] *(proposta)*. Cada uma entra nos catálogos de permissão, auditoria, rótulos do front e perfis modelo no mesmo ticket que a usa (lição F4-0209); distribuição aos perfis existentes só por ação explícita do dono.
- Todas as rotas com `.RequireSession()`, `.RequirePermission(...)`, `.WithName(...)`, resposta tipada; contrato regenerado no mesmo ticket. Toda mudança de estado audita na mesma unidade de trabalho. Dinheiro em centavos (`Money`), tempo por `IClock`, ids UUID v7, migrações novas com RLS desde a criação, nenhuma aplicada editada.
- **Front** (`app`, web): aba Financeiro com as abas do protótipo (`visao|pagar|receber|contas|dre|cat`), relatórios com a aba de custos (engenharia de cardápio, CMV teórico × real), calendário com camadas, assinatura iCal e convites, central de avisos (sino), importação com mapeamento e progresso, botão de exportar em listas. Carregamento sob demanda por tela dentro do orçamento de bundle (elevar só com aprovação do dono). Visual só pelo protótipo.
- **Control Tower**: prazos de retenção e restauração de arquivo aparecem nos parâmetros globais e na ficha da organização (`control`), com permissão da plataforma.

## Decisões do dono
Decididas pelo dono em 2026-12-24: as oito recomendações abaixo foram aprovadas como estão.
1. **Plano de contas padrão.** Recomendação: o do protótipo, em dois níveis. Receitas: Vendas no salão, Taxa de serviço, Eventos e locação, Outras receitas. Deduções: Descontos e cortesias, Taxas de cartão e vale, Impostos sobre vendas. Custos: Insumos e mercadorias (CMV). Despesas: Pessoal (folha e encargos, comissões), Ocupação (aluguel e condomínio), Utilidades (energia, água e gás; internet e telefone), Serviços (terceiros, manutenção), Marketing, Software e assinaturas, Despesas financeiras (tarifas, juros), Outras. Editável pela tela.
2. **Regime do DRE.** Recomendação: manter o padrão de hoje (receita e CMV por competência, despesas por caixa) e acrescentar a chave "despesas por competência" na tela, com o regime escrito no cabeçalho e no pacote do contador.
3. **Prazos de retenção e camada quente.** Recomendação: quente 24 meses (plano Piloto) e 12 meses em planos básicos futuros; financeiro e fiscal 5 anos completos (frio); vendas operacionais 5 anos (frio); auditoria 5 anos no banco e cópia fria; notificações 90 dias; log técnico 30 dias; anexos e XMLs junto do financeiro (5 anos). Aviso ao dono 15 dias antes de arquivar. Exclusão definitiva automática só depois de mais um ciclo de aprovação do dono (desligada até lá).
4. **Formato do pacote do contador.** Recomendação: ZIP mensal por unidade com CSVs (`;`, UTF-8 com BOM) de vendas por dia e método, recebimentos e repasses, contas pagas, contas abertas a pagar e a receber, extratos das contas financeiras, DRE e CMV; XMLs de NF-e de compra; índice com hash. Sem SPED nem OFX agora (exigem regras fiscais da Fase 10). Confirmar com o contador atual se CSV basta.
5. **Provedor da camada fria e do e-mail.** Recomendação: armazenamento S3-compatível barato (Cloudflare R2, sem custo de saída) para a camada fria e para o pacote do contador; e-mail transacional por um provedor com plano grátis (Resend ou Amazon SES) atrás da porta existente. Sem provedor, o arquivamento só roda em modo "exportar e conferir, sem apagar".
6. **Quem pode arquivar e restaurar.** Recomendação: arquivamento automático pela rotina (ninguém dispara à mão no app); restauração pedida pelo dono no app (`dados:restaurar-arquivo`) ou pelo suporte na Control Tower, sempre auditada e com aviso ao dono.
7. **Prazo do fiado e taxas das operadoras.** Recomendação: fiado vence em 30 dias por padrão (exceção por cliente); taxas e prazos de repasse digitados pelo dono por método (sem tabela pronta de operadora), começando com crédito D+30, débito D+1, Pix D+0, vale D+30.
8. **Escopo da central de avisos.** Recomendação: só central in-app e e-mail nesta fatia, com os avisos financeiros, de calendário, de relatório pronto, de arquivamento e de exportação incomum; push e os avisos das demais áreas (estoque, caixa, salão) entram depois no mesmo núcleo.

## Testing Decisions
- **Bom teste** olha só comportamento externo: o que a rota responde, o que fica gravado, o saldo depois do evento, o arquivo que sai; nunca a classe interna. Valores comparados em centavos exatos.
- **Seams**, do mais alto para o mais baixo, sem criar novos onde há um existente:
  1. **Rota HTTP autenticada contra PostgreSQL real** (padrão `*EndpointsTests` + `*EndpointsDatabase`, `DoisTenantsEndpointsTests`): todo ticket de back. Cada rota nova com permitido, negado e outra organização; a varredura de tabelas do `DoisTenantsEndpointsTests` passa a incluir as tabelas novas.
  2. **Caminho real do outbox** para efeitos entre módulos (pagamento por cartão gera recebível; estorno abate; turno fechado lança no caixa; conta paga resolve a Ação), com reentrega duplicada e reversão (prior art `tests/Outbox`).
  3. **Regras puras em unitário com FsCheck**: líquido e vencimento do repasse; rateio (soma exata); saldo da conta = soma dos lançamentos; classificação da engenharia de cardápio; CMV teórico × real; neutralização de fórmulas; recorrência e expansão iCal; manifesto e verificação do arquivo frio.
  4. **Porta da camada fria**: suíte de contrato única rodada contra a implementação em disco e contra um S3-compatível em contêiner (MinIO via Testcontainers) nas classes `*Integration*`.
  5. **Front**: componente e estado (Vitest + Testing Library), axe nos fluxos novos, e2e só do caminho crítico (pagar conta escolhendo a conta financeira, baixar repasse, abrir DRE, assinar iCal, importar com mapeamento).
- **Concorrência**: dois pagamentos simultâneos na mesma conta financeira e transferência cruzada A→B e B→A ao mesmo tempo sem impasse nem saldo errado; limite cumulativo de transferência respeita o teto (prior art `tests/Authorization`); arquivamento concorrente com venda nova não apaga linha fora do mês.
- **Arquivamento (critério de saída)**: um teste de integração arquiva um mês de uma organização com dados conhecidos, confere que as linhas saíram só daquela organização e daquele mês, que os relatórios do mês respondem igual pelos agregados, restaura e confere que cada linha voltou idêntica (mesmo id e conteúdo) e que um arquivo adulterado é recusado antes de apagar ou restaurar.
- **Relatórios longos (critério de saída)**: a ferramenta de carga gera 12 meses de uma casa grande (RNF1: 1.500 comandas/dia) e mede p95 de vendas, DRE, CMV e fluxo de 12 meses: < 10 s síncrono ou 202 com preparo assíncrono; relatório do dia < 3 s; o salão não perde a meta de latência durante a medição.
- **Pacote do contador (critério de saída)**: teste que gera o pacote de um mês conhecido e confere a lista de arquivos, os totais de cada CSV contra os relatórios do mesmo período, os XMLs e os hashes do índice.
- **iCal**: token errado, revogado, conta desativada e organização suspensa dão a mesma resposta genérica; permissão removida some do feed no acesso seguinte; feed sem valores.
- **Isolamento**: toda tabela nova entra nos testes de arquitetura de RLS; a camada fria é testada para nunca ler arquivo de outra organização (chave por organização: decifrar com a chave errada falha).
- Por ticket roda só a área alterada (memória "testes por área"); a suíte completa e o CI rodam no ticket de fechamento e nos tickets de dinheiro, trava e isolamento.

## Out of Scope
Importação de extrato bancário (OFX/CNAB) e Open Finance; partida dobrada; SPED, NFC-e e qualquer obrigação fiscal (Fase 10); orçamento por categoria (I9); folha de pagamento; push no navegador, WhatsApp e SMS; avisos das áreas de estoque, caixa e salão na central nova (só o núcleo e os avisos listados); sugestões de impacto do calendário (F15.11); relatórios agendados por e-mail; particionamento das tabelas (ADR com gatilho); exclusão definitiva automática ligada (fica desligada até aprovação); alerta de margem e simulador (F18.3, Fase 8); rentabilidade por evento; réplica de leitura; mudar o comportamento do que já foi entregue além do necessário para ligar as peças (pagamento de conta passa a pedir a conta financeira).

## Further Notes
- IDs: F4-0296 é a spec; os tickets são F4-0297..F4-0321.
- Ondas (paralelo por `Blocked by`): 1) 0297, 0298, 0305, 0308, 0309, 0310, 0315; 2) 0299, 0307, 0312, 0313, 0314, 0317, 0320; 3) 0300, 0301, 0318; 4) 0302, 0304, 0319; 5) 0303, 0306, 0311; 6) 0316; 7) 0321. Nenhum espera decisão do dono (aprovadas em 2026-12-24); ações do dono só para produção: chaves do Resend (0305) e do R2 (0315), `pg_dump` e OK antes do primeiro arquivamento real (0318).
- Ordem sugerida: prefactor (motor de importação neutro, plano de contas migrado das categorias); contas financeiras e lançamentos; contas a receber e métodos com taxa; fluxo e DRE; núcleo de avisos; relatórios avançados e agregados mensais; calendário; importação e exportação; pacote do contador; camada fria, arquivamento e restauração; fechamento (carga de 12 meses, suíte completa, CI verde no dev-v2).
- Produção não tem backup de banco (`docs/agents/project.md`): o arquivamento só apaga depois da leitura conferida, e o primeiro arquivamento real em produção exige `pg_dump` manual antes e aprovação do dono.
- ADRs novos esperados: contas financeiras e lançamentos; contas a receber e repasse; ciclo de vida dos dados (camada fria, sem particionar, gatilho); central de avisos; iCal.
- Limite conhecido herdado (ADR-025): a reconstrução recalcula o dia pela agenda atual da unidade; com arquivamento, meses frios deixam de ser reconstruíveis por definição.
