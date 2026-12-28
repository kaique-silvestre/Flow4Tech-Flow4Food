# Gestão avançada: margem e simulador, doses no inventário, resultado por evento, compras avançadas e assistente de IA (Fase 8)

Fatia: S-12
Aberta: 2026-12-27
Fechada: em andamento
Tickets: F4-0354..F4-0380

Status: ready-for-agent. Itens *(proposta)* foram decididos pelo assistente e valem até o dono vetar; o que falta o dono responder está em "Decisões do dono". Origem: R11 de `06-roadmap.md` (Fase 8); F18.3, F18.4, F18.7, F18.8 e F19 de `02-features.md`; §Gestão avançada e §Assistente de IA de `02d`; `02f` (margem corroída); U de Compras e U3 de `05-ux-design.md`; telas de Compras (abas "A pedir" e "Preços", janela da compra) e assistente em `prototipos/index.html`. Spec: F4-0354.

## Problem Statement
O sistema já registra venda, ficha, estoque, compra e financeiro, mas o dono ainda precisa cruzar tudo de cabeça:
- Quando a cachaça ou a batata sobe de preço, ninguém avisa que o prato passou a dar pouco lucro. O dono descobre no fim do mês, e não sabe por quanto deveria vender.
- A dose já baixa os ml da garrafa pela ficha, mas na contagem alguém precisa converter "três fechadas e uma pela metade" em ml de cabeça.
- O pagode de sexta enche a casa, mas o dono não sabe se pagou o cachê.
- Para comprar, alguém olha o estoque, lembra do fornecedor e escreve a lista no WhatsApp. O pedido não fica no sistema, então ninguém confere o que chegou contra o que foi pedido, nem vê quem está cobrando mais caro.
- Não há limite de gasto por categoria: o estouro aparece no DRE, quando já aconteceu.
- Para tirar uma dúvida ou achar um número, é preciso saber em qual tela ele está.

## Solution
- **Margem:** cada produto tem uma margem-alvo (própria, da categoria ou da casa). Quando o custo de um insumo muda, o sistema recalcula os produtos que o usam e avisa quais ficaram abaixo do alvo, com um preço sugerido. Um simulador responde "e se eu subir 5%?" com margem, CMV% e resultado, e aplica o preço para quem pode.
- **Doses:** na contagem do estoque, a pessoa informa as garrafas fechadas e o nível da aberta, e o sistema converte.
- **Resultado por evento:** o evento do calendário ganha cachê, custos e couvert. Depois dele, o sistema mostra vendas, custo, lucro e a comparação com o previsto e com dias parecidos sem evento.
- **Compras:** a aba "A pedir" monta a lista por fornecedor, vira pedido em PDF para baixar ou compartilhar, e o recebimento é conferido contra o pedido. Preço que subiu e melhor fornecedor ficam visíveis. Cada categoria de despesa pode ter um orçamento mensal, com aviso em 80% e 100%.
- **Assistente de IA:** um chat, com a chave de IA do próprio cliente, que tira dúvidas do sistema, consulta os dados que a pessoa já pode ver e a leva até a tela certa. Também abre comanda, lança itens, dá desconto e cancela item, sempre com um cartão de confirmação e dentro do que a pessoa já pode fazer.

## User Stories
Margem-alvo e alerta
1. Como dono, quero definir a margem-alvo da casa, para ter uma régua sem configurar produto por produto.
2. Como dono, quero definir a margem-alvo de uma categoria, para cobrar mais de drinque do que de água.
3. Como dono, quero definir a margem-alvo de um produto, para tratar exceções.
4. Como gerente, quero ver de onde vem o alvo de cada produto (próprio, categoria ou casa), para entender o alerta.
5. Como dono, quero que a mudança no custo de um insumo recalcule os produtos que o usam, também por sub-receita, para não depender de conferência manual.
6. Como dono, quero ser avisado quando um produto cai abaixo do alvo, uma vez por queda, para não receber o mesmo aviso toda hora.
7. Como dono, quero ignorar variações pequenas de custo, com limite configurável, para só ver o que importa.
8. Como gerente, quero uma lista dos produtos abaixo do alvo, com custo, preço, margem, alvo e o insumo que mais pesou, para decidir por onde começar.
9. Como gerente, quero que o aviso suma quando a margem voltar ao alvo, para a lista refletir o agora.
10. Como gerente, quero ver à parte os produtos sem ficha ou com custo incompleto, para completar o cadastro em vez de confiar em número errado.
11. Como dono com mais de uma unidade, quero margem por unidade, porque custo e preço mudam entre elas.

Simulador e preço
12. Como dono, quero o preço sugerido que recupera a margem-alvo, para não fazer conta.
13. Como dono, quero escolher a terminação do preço (sem arredondar, ,00, ,50, ,90 ou ,99), para manter o padrão do cardápio.
14. Como dono, quero que o arredondamento nunca deixe a margem abaixo do alvo, para a sugestão valer.
15. Como dono, quero simular um aumento em percentual ou um preço novo, para um produto, vários ou uma categoria.
16. Como dono, quero ver preço, margem, CMV% e lucro bruto antes e depois, no período que eu escolher, para medir o efeito.
17. Como dono, quero informar uma queda de volume esperada, para ver se o aumento ainda compensa.
18. Como dono, quero ver quanto posso perder de volume antes de o aumento deixar de valer, para medir o risco.
19. Como dono, quero aplicar os preços simulados de uma vez, para não abrir produto por produto.
20. Como dono, quero que aplicar respeite a permissão e o limite de variação de quem aplica, para o gerente não passar do combinado.
21. Como dono, quero que, se um preço da lista for recusado, nenhum seja aplicado, para não ficar pela metade.
22. Como dono, quero o histórico de preços de cada produto (quem, quando, de quanto para quanto e por qual caminho), para entender o passado.
23. Como contador, quero simular sem poder aplicar, para analisar sem risco.

Doses e garrafas
24. Como estoquista, quero contar garrafas fechadas e a aberta por nível (cheia, 3/4, metade, 1/4) ou em ml, para a contagem ser rápida e certa.
25. Como estoquista, quero ver o total em ml ou litros antes de salvar, para conferir a conversão.
26. Como dono de casa que não vende dose, quero não ver nada disso, para a contagem continuar simples.

Resultado por evento
27. Como dono, quero informar no evento o cachê e os custos previstos (som, segurança, divulgação), para saber quanto preciso vender.
28. Como dono, quero informar o valor do couvert e o produto que o representa no cardápio, para ele entrar na conta sem lançar duas vezes.
29. Como dono, quero dizer o tipo do evento e a atração, para comparar pagode com jogo e uma banda com outra.
30. Como dono, quero que um evento que se repete herde os valores, e que eu mude só uma data, para não digitar toda semana.
31. Como dono, quero registrar o custo real, para comparar com o previsto.
32. Como dono, quero gerar a conta a pagar do cachê a partir do evento, para não digitar de novo no financeiro.
33. Como dono, quero ver vendas, CMV, custos e resultado do evento, para saber se valeu.
34. Como dono, quero que a conta use o que foi lançado durante o evento, mesmo depois da meia-noite, para bater com a noite.
35. Como dono, quero comparar com os mesmos dias da semana sem evento, para saber quanto o evento trouxe a mais.
36. Como dono, quero o ranking por tipo e por atração, para decidir quem chamar de novo.
37. Como dono, quero saber quanto preciso vender para empatar, para combinar o cachê.
38. Como gerente, quero ver quando dois eventos ocupam a mesma hora, para não somar a mesma venda duas vezes sem saber.
39. Como garçom, quero continuar vendo o evento no calendário sem ver cachê nem resultado, para manter o sigilo.

Preços de compra e fornecedores
40. Como comprador, quero ver os insumos que subiram além do limite, com a média anterior e o último preço, para negociar.
41. Como dono, quero ser avisado do aumento quando a compra é recebida, para saber na hora.
42. Como comprador, quero o ranking de fornecedores por insumo, com selo de melhor preço, para escolher.
43. Como comprador, quero a comparação na mesma unidade (kg, L, un), para caixa e fardo não confundirem.
44. Como dono, quero cadastrar a rotina do fornecedor (dias de entrega, horário limite, antecedência) e a condição de pagamento, para o sistema dizer até quando pedir.
45. Como dono, quero dizer o fornecedor preferido de cada insumo, para o pedido ir ao lugar certo.

A pedir e pedido ao fornecedor
46. Como comprador, quero a lista do que está abaixo do mínimo, agrupada por fornecedor, para não esquecer nada.
47. Como comprador, quero a quantidade sugerida pelo consumo recente, arredondada para a embalagem, para pedir o que o fornecedor vende.
48. Como comprador, quero ver quanto tempo o estoque ainda dura, para saber o que é urgente.
49. Como comprador, quero ver o prazo para pedir a cada fornecedor, para não perder a entrega.
50. Como comprador, quero que o que já foi pedido apareça como "já pedido", para não comprar em dobro.
51. Como comprador, quero ver à parte os insumos sem fornecedor, para completar o cadastro.
52. Como comprador, quero criar o pedido a partir da sugestão ou do zero e mudar itens enquanto for rascunho, para ajustar antes de mandar.
53. Como comprador, quero baixar o pedido em PDF, para mandar do meu jeito.
54. Como comprador no celular, quero compartilhar o PDF direto no WhatsApp, para o fornecedor receber na hora.
55. Como comprador, quero marcar o pedido como enviado e depois como confirmado, para todos saberem em que pé está.
56. Como dono, quero que preços só saiam no PDF se eu quiser, para não entregar minha referência ao fornecedor.
57. Como estoquista, quero receber a mercadoria a partir do pedido, para conferir o que veio contra o que foi pedido.
58. Como comprador, quero que a NF-e do fornecedor encontre o pedido enviado, para receber sem digitar.
59. Como dono, quero que mudar um pedido já enviado o devolva a rascunho, para o fornecedor não ficar com versão antiga sem ninguém notar.

Orçamento
60. Como dono, quero definir um orçamento mensal por categoria de despesa e unidade, para ter um teto.
61. Como dono, quero copiar o orçamento do mês anterior, para não digitar tudo de novo.
62. Como dono, quero ver previsto × realizado com o que falta, para acompanhar durante o mês.
63. Como dono, quero ser avisado em 80% e em 100%, uma vez por faixa e mês, para agir antes do estouro.
64. Como dono, quero que o orçamento avise e não bloqueie, para a casa não parar.

Assistente de IA: uso
65. Como gerente, quero perguntar como se faz algo no sistema, para não procurar no manual.
66. Como dono, quero perguntar "quanto vendi ontem?" e receber o número certo com o link da tela de origem, para conferir.
67. Como gerente, quero dizer "me leve ao DRE", para chegar à tela sem decorar o menu.
68. Como garçom com acesso, quero que o assistente só use o que eu posso ver, para não vazar dado.
69. Como pessoa em uma unidade, quero respostas da unidade em que estou, para não misturar as casas.
70. Como pessoa, quero que o assistente diga quando não tem permissão ou não encontrou, para não receber número inventado.
71. Como pessoa, quero ver a resposta chegando aos poucos e poder parar, para não esperar no escuro.
72. Como pessoa, quero continuar, rever e apagar minhas conversas, para controlar meu histórico.
73. Como pessoa no celular, quero o assistente sem cobrir os botões do salão, para não atrapalhar o serviço.
74. Como pessoa, quero que um erro do provedor seja explicado em linguagem simples, para saber o que fazer.
75. Como pessoa que pede algo que o assistente não faz (estornar pagamento, mudar preço), quero que ele diga isso e abra a tela certa, para eu mesmo fazer.

Assistente de IA: configuração e segurança
76. Como dono, quero cadastrar, testar, trocar e remover a chave de IA, para usar minha própria conta.
77. Como dono, quero que a chave nunca apareça de novo inteira, para ninguém copiar.
78. Como dono, quero escolher provedor e modelo, para controlar custo e qualidade.
79. Como dono, quero uma chave diferente por unidade ou a mesma para todas, para separar o gasto.
80. Como dono, quero aceitar um aviso claro de que dados serão enviados ao provedor, para decidir sabendo.
81. Como dono, quero ligar e desligar categorias de dado para a IA, com dados pessoais de clientes sempre fora, para proteger a casa.
82. Como dono, quero limitar mensagens por pessoa por dia e um teto mensal da organização, para não ter susto na conta.
83. Como dono, quero ver o consumo por pessoa e unidade, para saber quem usa.
84. Como dono, quero escolher por quanto tempo as conversas ficam guardadas, para seguir minha política.
85. Como dono sem chave, quero ver o convite para configurar, e os demais não verem nada, para a tela não oferecer o que não funciona.

Assistente de IA: ações com confirmação
86. Como garçom, quero dizer "abre a mesa 12 e lança 3 chopes", para atender sem procurar nos menus.
87. Como garçom, quero ver um cartão com a comanda, os itens, as quantidades e os valores antes de gravar, para conferir o que ele entendeu.
88. Como gerente, quero pedir um desconto em percentual ou valor e ver quanto a conta passa a dar, para confirmar com segurança.
89. Como gerente, quero pedir o cancelamento de um item, com motivo e o aviso de que já foi para a cozinha, para saber a consequência.
90. Como pessoa, quero que nada seja gravado sem eu tocar em Confirmar, para um engano da IA não virar prejuízo.
91. Como dono, quero que o assistente respeite a permissão e o limite de desconto de quem pede, para ninguém passar do combinado por outro caminho.
92. Como pessoa, quero que o cartão perca a validade se a comanda mudar ou o tempo passar, para não confirmar algo velho.
93. Como pessoa em rede ruim, quero que tocar duas vezes em Confirmar grave uma vez só, para não duplicar item.
94. Como pessoa, quero que, havendo dúvida sobre a comanda ou o produto, ele pergunte em vez de escolher, para não lançar na mesa errada.
95. Como dono, quero ver na auditoria quem confirmou e que foi pelo assistente, com o pedido original e o modelo, para rastrear.
96. Como dono, quero desligar as ações e manter as consultas, para começar com calma.

Plataforma
97. Como plataforma, quero que nenhuma margem, evento, pedido, orçamento, chave ou conversa de uma organização apareça para outra, para manter o isolamento.
98. Como plataforma, quero que texto de cadastro não consiga mandar no assistente, para um nome de produto malicioso não virar ordem.
99. Como plataforma, quero ligar e desligar cada área por cliente na Control Tower, para seguir o plano contratado.
100. Como plataforma, quero que recalcular a margem não deixe o lançamento do garçom mais lento, para manter a meta do salão.
101. Como plataforma, quero que o suporte, ao entrar como cliente, não use o assistente nem veja conversas ou chave, para respeitar o sigilo.

## Implementation Decisions
Reaproveitamento (nada é refeito)
- **Fichas e custo** (`Estoque`, ADR-023): custo pela ficha, custo incompleto, margem e o limite `estoque.margem-minima`. **Compras** (à vista, a prazo e agendada, recebimento em partes, NF-e, histórico de preços pagos). **Alertas de estoque** como modelo de aviso que só dispara na transição. **Calendário** com recorrência e exceção por ocorrência. **Plano de contas, contas a pagar e DRE**. **Base de leitura de relatórios** (ADR-025), engenharia de cardápio e CMV teórico × real. **Central de avisos** (ADR-027), **outbox** (ADR-003), **configurações em camadas** (ADR-013), **funcionalidades por cliente** da Control Tower, **registro de telas e busca** do app, **envelope AES-256-GCM** com chave por organização da camada fria.

Simplicidade (vale para toda tela da fase)
- O dono quer um sistema simples de usar. Cada área funciona com os valores padrão, sem configurar nada antes; o ajuste fino fica atrás de "Mais opções".
- Nenhum item novo no menu principal: as telas entram como abas das que já existem. Área desligada ou sem permissão não aparece, e margem, resultado de evento, orçamento e assistente nascem desligados: a casa liga o que quiser usar.
- Cada tela abre com a resposta em uma frase ("4 produtos dão menos lucro do que deveriam") e uma ação principal; tabela e detalhe vêm depois. Palavras do dia a dia: "lucro por venda" antes de "margem", e nada de "CMV" fora dos relatórios.
- Quem trabalha no salão não ganha passo novo por causa desta fase.

Margem-alvo e monitor (em `Estoque`)
- Alvo por produto e por categoria em tabela própria; a régua da casa é a configuração existente `estoque.margem-minima`, que passa a se chamar "margem-alvo da casa" na tela, sem trocar a chave. Resolução pura: produto > categoria (subindo ao pai) > casa. Só margem, não CMV-alvo: um é o complemento do outro *(proposta)*.
- Um consumidor idempotente de `estoque.movimentado` guarda o último custo de referência por insumo e unidade. Se o custo médio mudou além de `margem.variacao-minima-percentual` (padrão 3), recalcula os produtos cuja ficha, direta ou por sub-receita, usa o insumo. Mudança de ficha, de preço ou de alvo também reavalia o produto.
- A situação "abaixo do alvo" é gravada por produto e unidade, com o instante da queda; abre e fecha como o alerta de estoque. Aviso novo `margem.produto-abaixo` (Ação, atenção, `margem:ver`), **agrupado**: um aviso por unidade com a contagem, e não um por produto *(proposta)*.
- Preço usado: o da unidade, sem promoção. Custo incompleto nunca gera alerta; vai para a lista "sem custo completo".
- Tudo fora da transação da venda e da compra.

Simulador e preço
- Regra pura: preço para o alvo = custo ÷ (1 − alvo), arredondado para cima até a terminação de `margem.terminacao-do-preco` (`livre|00|50|90|99`, padrão `90`). O resultado nunca fica abaixo do alvo.
- Volume: vendas normais do produto na base de leitura (cortesia e brinde fora), no período escolhido (padrão 30 dias, até 92). Mostra receita, CMV%, lucro bruto e volume de equilíbrio. Queda de volume é informada pela pessoa; o sistema não estima elasticidade. Mora em `Relatorios`, que já enxerga `Estoque` e `Cardapio`.
- Aplicar vai pelo caminho de preço que já existe no `Cardapio`, com `cardapio:preco-alterar` e seu limite. A permissão `preco:aplicar_sugestao` de `02d` **não** é criada, porque seria uma segunda porta para o mesmo ato *(proposta)*. Até 100 produtos por vez, tudo ou nada, com a versão de cada produto: quem mudou no meio recebe conflito.
- **Histórico de preços** no `Cardapio`: tabela append-only escrita por todo caminho que muda preço (base, promoção, preço da unidade, planilha e simulador), com origem. Começa vazio; não se reconstrói o passado pela auditoria.

Doses e garrafas (em `Estoque`)
- **Já existe:** insumo em ml, embalagem ("garrafa 750 ml"), ficha da dose em ml, baixa na venda e custo da dose pela ficha. Nada disso muda.
- **Entra só a contagem:** a linha do inventário de um insumo em ml com embalagem aceita fechadas + aberta (nível em quartos ou ml), convertidas para a unidade base numa regra pura. O campo da garrafa aberta fica recolhido atrás de "Tem garrafa aberta?"; quem não usa conta como hoje. Sem configuração, permissão ou tabela nova.
- **Controle de barril fora**, por decisão do dono. Sem ele, registrar a abertura de cada garrafa também sai: daria trabalho ao barman e quase nenhuma informação, porque o consumo já vem das vendas e a perda aparece no inventário e no CMV teórico × real, que já existe *(proposta)*.

Resultado por evento
- `Calendario` guarda o **financeiro do evento**: tipo, atração, custos (descrição, previsto, real), couvert (valor e produto do cardápio) e consumação mínima, só informativa *(proposta)*. A série guarda o padrão e cada ocorrência pode ter o seu, no modelo de exceção existente. Vale só para `evento` com hora de início e fim e unidade definida.
- Rotas do financeiro do evento são separadas das do calendário: a leitura comum do evento **não** devolve esses valores.
- Couvert é vendido como produto comum; o evento aponta para ele, o que separa "couvert" de "consumo" no resultado sem somar duas vezes. Não se cria cobrança automática por pessoa.
- **Resultado** em `Relatorios` (aresta nova `Relatorios -> Calendario`): itens de comandas fechadas **lançados** na janela do evento, no fuso da unidade e atravessando a meia-noite, menos descontos proporcionais, CMV congelado e custos (real quando houver, senão previsto, dizendo qual). Taxa de serviço e gorjeta ficam fora.
- Apuração provisória até todas as comandas da janela fecharem; depois é **congelada**, para continuar disponível quando o mês for arquivado, com ação de recalcular enquanto o mês estiver quente.
- Comparação: média das últimas quatro ocorrências do mesmo dia da semana, na mesma janela, sem evento e com a casa aberta; com menos de duas, a tela diz que não há base. Eventos sobrepostos recebem a venda inteira cada um, com aviso visível, e o ranking os marca *(proposta)*.
- Ponto de equilíbrio = custos ÷ margem de contribuição da janela (ou da média comparada, antes do evento).
- Gerar conta a pagar usa o contrato de `Financeiro` com chave de idempotência por custo e ocorrência; o vínculo impede gerar duas vezes.

Compras avançadas
- **Fornecedor** ganha condição de pagamento, rotina (dias de entrega, horário limite, antecedência) e se mostra preço no pedido. **Preferido** é por insumo; sem escolha, vale o único fornecedor ligado ao insumo; com vários e sem escolha, cai em "sem fornecedor preferido".
- **Preços:** aumento = último preço por unidade base contra a média das compras anteriores do mesmo fornecedor e insumo, em até 180 dias, com pelo menos uma anterior; limite `compras.aumento-percentual` (padrão 10). Avaliado no consumidor de `compra.recebida`, com aviso `compra.preco-subiu`. Ranking pelo último preço de cada fornecedor. Compra estornada não conta.
- **A pedir:** insumos ativos com alerta de mínimo aberto. Quantidade = maior entre o que falta para duas vezes o mínimo e cinco dias de consumo médio dos últimos 28, arredondada para cima na embalagem da última compra. "Dura" = disponível ÷ consumo médio. Desconta o que está em pedido ou compra ainda não recebida.
- **Pedido** é a própria compra **agendada**, com estado do pedido `rascunho → enviado → confirmado`, como no protótipo; não nasce uma segunda entidade, e receber já é o fluxo atual. Compras agendadas existentes ficam sem estado de pedido. Rascunho aceita trocar itens com versão, não aparece como entrega esperada e não é sugerido pela NF-e. Alterar um enviado devolve a rascunho, com auditoria.
- Data prevista vem da rotina do fornecedor e pode ser mudada.
- **PDF** gerado no servidor por um escritor mínimo próprio (texto e linhas, fonte padrão, acentos), seguindo o precedente do escritor de XLSX, sem pacote novo *(proposta)*. Traz casa, fornecedor, número, data prevista, itens e observação.
- **Enviar** nesta fase = baixar ou usar o compartilhamento do aparelho e marcar como enviado. E-mail entra quando existir uma conta de envio, com anexo na porta de e-mail; WhatsApp automático fica fora.

Orçamento (em `Financeiro`)
- `orcamentos`: mês, unidade (ou organização), categoria de despesa do plano de contas e valor. Realizado pela mesma leitura de despesas do DRE por competência, incluindo rateio, para os números baterem. CMV fica fora; só despesas *(proposta)*.
- Faixas de 80% e 100% avaliadas quando nasce, muda ou é cancelada uma conta; cada faixa avisa uma vez por mês e categoria (`orcamento.perto-do-limite`, `orcamento.estourado`). Nunca bloqueia lançamento.

Assistente de IA (módulo novo `Assistente`)
- **Módulo fundo e isolado:** `Assistente` conhece conversas, chave, limites, consumo e duas portas: `IProvedorDeIa` e `IFerramentaDoAssistente`. Só depende de `Organizacao`. As ferramentas são adaptadores compostos na `Api`, que já enxerga todos os módulos; assim ele não vira dependente do sistema inteiro.
- **Permissão dentro da ferramenta.** Hoje quem autoriza é a rota, e os serviços de Application confiam nela. Cada ferramenta declara as permissões da rota equivalente e o executor chama `IAuthorizationEngine.DecidirAsync` **antes** de executar, com a sessão da pessoa. Ferramenta sem permissão declarada não sobe (teste de arquitetura). A IA nunca recebe organização, unidade ou pessoa como parâmetro.
- **Ferramentas de leitura e navegação** iniciais: ajuda do sistema, telas, vendas e comparação, produtos mais vendidos, comandas abertas, fila da cozinha, estoque baixo, compras e a pedir, situação do caixa, contas a pagar e receber, DRE, margem e resultado de evento.
- **Ações: abrir comanda, lançar itens, dar desconto e cancelar item.** São as únicas nesta fase. O modelo **nunca grava**: a ferramenta de ação só cria uma **proposta**, e quem grava é a rota de confirmação, chamada pelo toque da pessoa e fora do alcance do modelo.
- **Proposta** (`propostas_do_assistente`): pessoa, sessão, unidade, tipo, dados já resolvidos pelo servidor, versão da comanda, valores antes e depois, pedido original, modelo e validade de 5 minutos. O cartão é montado pelo servidor a partir desses dados, nunca do texto do modelo. Uma ação por cartão; lançar itens é uma rodada, até 20 linhas. Comanda ou produto ambíguo não gera proposta: a ferramenta devolve as opções e o assistente pergunta.
- **Confirmar** só vale para a mesma pessoa, na mesma sessão e unidade. Pede de novo a decisão ao motor, com os limites e valores do momento, confere a versão da comanda (mudou: proposta vencida, com novo cartão) e chama o **mesmo serviço de Application** da tela. O id da proposta é a chave de idempotência. Nenhuma regra de desconto, estoque, caixa ou cozinha é repetida no assistente.
- **Toda ação pede confirmação**, sem opção de dispensar; `ia:acao-sem-confirmacao` e lote ficam fora. Se a pessoa não tem a permissão ou passa do limite, não há cartão e o assistente explica. Confirmar exige rede: não entra na fila de ações do PWA.
- **Auditoria dupla:** a linha normal da ação, no nome da pessoa, leva a marca de que foi via assistente, com a proposta, o pedido original e o modelo, na mesma unidade de trabalho. O pedido original passa pela regra de `SensitiveData`.
- Configuração `assistente.acoes` (organização e unidade, padrão desligada) separa consultar de agir, sob `ia:configurar-dados` *(proposta)*.
- **O que a IA vê** = categoria ligada ∩ permissão da pessoa. Categorias: vendas e comandas, cozinha, estoque e compras, caixa, financeiro, cardápio e custos, equipe. **Dados pessoais de clientes não existem** em nenhuma ferramenta nesta fase, nem como opção; nome da comanda, observações livres e contato saem do retorno.
- **Texto não confiável:** resultado de ferramenta vai separado das instruções e marcado como dado. Não há internet nem link externo, e nenhuma ferramenta grava: o pior caso de uma instrução escondida é uma resposta errada ou um cartão indevido, que mostra os dados reais e só vale se a pessoa confirmar. O app mostra a resposta como texto simples com formatação mínima: sem HTML, sem imagem e com navegação só para rotas do registro de telas que a pessoa pode abrir.
- **Provedores:** Anthropic, OpenAI e Google por adaptador, sobre `HttpClient`, com endereço fixo por provedor (a pessoa nunca digita URL). A lista de modelos vem do próprio provedor ao testar a chave, para não envelhecer no código. Começa por Anthropic; os outros dois entram em ticket próprio *(proposta)*. Cada adaptador é escrito com a documentação atual do provedor aberta.
- **Chave:** AES-256-GCM com chave por organização derivada de `ASSISTENTE_MASTER_KEY` (variável nova, separada da camada fria), com versão no envelope. Rotas devolvem só provedor e os quatro últimos caracteres. Entra em `SensitiveData`; nunca em log, auditoria ou erro. Sem a variável, a configuração diz que o recurso não está disponível.
- Chave da organização vale para as unidades; a unidade pode ter a sua ou ser marcada "sem IA". Ativar exige aceitar o aviso, auditado com a versão do texto; trocar de provedor pede novo aceite.
- **Conversa:** resposta por SSE, com cancelamento. Até 8 chamadas de ferramenta por pergunta, tempo e tamanho de resultado limitados; histórico enviado com teto. Resposta interrompida fica marcada.
- **Limites:** mensagens por pessoa por dia (padrão 50) e teto mensal de tokens da organização, com aviso em 80% e recusa em 100%. Reserva antes da chamada e acerto depois, para duas perguntas simultâneas não furarem o teto. Consumo em tokens, sem converter em reais, porque preço de provedor muda *(proposta)*.
- **Conversas** visíveis só para a própria pessoa; a permissão de ver as de outros fica fora *(proposta)*. Retenção `assistente.retencao-dias` (padrão 90). Conversas não vão para a camada fria. Auditoria registra configuração, aceite e cada ferramenta usada (nome e resultado permitido ou negado), sem o texto da conversa; só a ação confirmada leva o pedido que a originou.
- **Ajuda:** as respostas sobre o sistema saem de um conjunto fechado, os guias de uso e o registro de telas, empacotados na publicação. O registro de telas continua com uma fonte só, no app, exportada para a `Api` por geração conferida no CI.
- **Impersonação:** sessão de suporte não usa o assistente nem vê conversas, consumo por pessoa ou configuração.
- **Front:** painel lateral na web e tela cheia no celular em Mais; no salão do celular não há botão flutuante, para não cobrir as ações. Visual pelo protótipo do assistente. Carregado sob demanda.

Permissões novas (kebab-case, com a distribuição de `02d`)
- `margem:ver`, `margem:configurar-alvo` [A], `margem:simular`; `evento:ver-resultado`, `evento:editar-financeiro` [A]; `pedido-compra:criar`, `pedido-compra:enviar` [A]; `orcamento:ver`, `orcamento:gerenciar` [A]; `ia:usar`, `ia:configurar-chave` [A], `ia:configurar-dados` [A], `ia:configurar-limites` [A], `ia:ver-consumo`.
- Histórico e ranking de preços usam `compra:ver-precos`, que já existe.
- Cada uma entra no catálogo, na matriz, nos perfis modelo, no seed, nos rótulos e nas listas fechadas dos testes, no ticket que a usa. Perfis já criados pelas organizações só mudam por ação do dono.

Transversal
- **Arestas novas** em `modules.dependencies.json`: `Estoque -> Notificacoes`, `Compras -> Notificacoes`, `Relatorios -> Calendario` e `Assistente -> Organizacao`. `Calendario -> Financeiro` já existe. Nenhuma forma ciclo.
- Toda rota com sessão, permissão, nome e resposta tipada; contrato regenerado e isolamento declarado no mesmo ticket. Prefixo de rota novo entra no proxy de desenvolvimento, no Vercel e nos dois Caddyfiles.
- Toda mudança de estado audita na mesma unidade de trabalho; dinheiro em centavos, quantidade em decimal exato, `IClock`, UUID v7 e RLS desde a criação.
- Tabelas novas guardam ids de comanda e item **sem FK**, porque uma FK impediria o arquivamento mensal.
- Áreas ligáveis na Control Tower: `margem`, `resultado-de-evento`, `orcamento` e `assistente`. O pedido ao fornecedor segue a área de compras.
- **ADRs novos:** 040 margem-alvo e histórico de preços; 041 resultado por evento; 042 pedido ao fornecedor; 043 assistente de IA.
- Telas novas em Cardápio (Margem), Compras (A pedir, Preços), Financeiro (Orçamento) e Calendário (aba Financeiro do evento). Onde o protótipo não tem a tela (margem, resultado do evento e orçamento), usa-se o design system e os padrões das telas vizinhas, com imagens para o dono ver antes de fechar o ticket.

## Decisões do dono
1. **Alcance do assistente. Decidido em 2026-12-27:** além de responder e navegar, também executa ações (lança itens, dá desconto e cancela), sempre pedindo confirmação. A recomendação era só responder e navegar.
2. **Limite de tamanho do app. A pedir quando houver medida.** O app usa cerca de 473 dos 500 kB de código permitidos e esta fase deve passar disso. O aumento da cozinha valia só para ela.
3. **Controle de barril. Decidido em 2026-12-27:** fora da fase, por ser específico demais. As outras frentes ficam, como opcionais: quem não usa não vê.
4. **Já informadas ao dono, valem até veto:** pedido ao fornecedor em PDF, sem e-mail por enquanto; painel de exceções (F18.5) e documentos com vencimento (F18.6) fora da fase, como o plano já dizia.

## Testing Decisions
- **Bom teste** olha só comportamento externo: o que a rota responde, o que ficou gravado, o saldo e o aviso depois do evento, o arquivo que sai. Nunca a classe interna.
- **Seams**, do mais alto para o mais baixo. Todos já existem, menos o 4:
  1. **Rota HTTP autenticada contra PostgreSQL real** (padrão `*EndpointsTests` com `*EndpointsDatabase`, `DoisTenantsEndpointsTests` e `IsolamentoPorContrato`): é o principal, em todo ticket de back. Cada rota com caso permitido, negado e de outra organização.
  2. **Caminho real do outbox** (prior art: consumidores de estoque, financeiro e cozinha): compra recebida muda custo, abre a margem abaixo do alvo e avisa uma vez; conta lançada cruza 80%. Sempre com entrega repetida e fora de ordem.
  3. **Regras puras com FsCheck:** o preço sugerido nunca fica abaixo do alvo e sempre tem a terminação pedida; resolução do alvo; conversão de fechadas + aberta para a unidade base; janela do evento com virada do dia; sugestão de compra nunca abaixo do necessário e múltipla da embalagem; faixas do orçamento.
  4. **Provedor de IA simulado (novo):** um servidor HTTP local no lugar do provedor, na ponta de `IProvedorDeIa`, com roteiro de respostas, streaming, chamada de ferramenta, erro, lentidão e queda. Os testes entram pela rota HTTP do assistente; nenhum teste do CI chama provedor real nem precisa de chave.
  5. **Front:** componente e estado (Vitest e Testing Library), axe nas telas novas e e2e só do caminho crítico: custo sobe → produto na lista → aplica preço; contagem com garrafa aberta; a pedir → pedido → receber; pergunta ao assistente → abre a tela; pedido de lançamento → cartão → confirmar → item na comanda.
- **Segurança do assistente:** a mesma pergunta feita por dono, garçom e contador só devolve o que cada um vê na rota equivalente; categoria desligada; outra unidade e outra organização; nome de produto com instrução escondida não muda ferramentas nem permissões; a chave não aparece em resposta, log, auditoria ou erro; ferramenta desconhecida ou com argumento inválido é recusada.
- **Ações do assistente:** sem confirmar, nada muda no banco; confirmar duas vezes grava uma vez; proposta de outra pessoa, sessão, unidade ou organização, vencida ou com a comanda alterada é recusada; permissão ou limite retirado entre o cartão e o toque é respeitado; o efeito, o estoque e os eventos são iguais aos da rota da tela; um texto escondido em nome de produto não consegue confirmar nada.
- **Concorrência:** dois aplicarem preço no mesmo produto; receber e editar o mesmo pedido; duas perguntas no fim do teto.
- **Arquivamento:** mês com evento e venda arquiva e volta; o resultado congelado continua legível com o mês arquivado.
- **Critério de saída (testes `R11_`):** uma simulação de um mês (compras com aumento, eventos semanais, pedidos e orçamento) confere margem, resultado e realizado contra valores calculados à parte; o envio da rodada mantém a meta de latência com os consumidores novos ligados. A validação com um mês de operação real, pedida pelo roadmap, depende do piloto e fica registrada como pendência, sem segurar o fechamento.
- Por ticket roda só a área alterada; suíte completa e CI no fechamento.

## Out of Scope
Outras ações do assistente (pagamento, estorno, fechar comanda, caixa, preço, estoque, cadastro), ação sem confirmação e em lote, voz, dados pessoais de clientes e ver conversas de outras pessoas; envio automático por e-mail ou WhatsApp; painel de exceções (F18.5) e documentos e manutenção (F18.6); variantes de produto; controle de barril (abertura, troca, rendimento, espuma e torneira) e registro de garrafa aberta fora da contagem; sensor de vazão ou balança; cobrança automática de couvert ou consumação mínima por pessoa; venda de ingresso; previsão de demanda e elasticidade de preço; mudança automática de preço; cotação com vários fornecedores e portal do fornecedor; lote e validade; orçamento de receita e de CMV; bloqueio de gasto pelo orçamento; Fase 10 (NFC-e, maquininha e Pix automático).

## Further Notes
- IDs: F4-0354 é a spec; os tickets são F4-0355..F4-0380. Migrações reservadas de 0820 a 1079, dez por ticket.
- Ondas (paralelo por `Blocked by`): 1) 0355, 0356, 0360, 0361, 0365, 0366, 0370, 0372; 2) 0357, 0358, 0362, 0363, 0367, 0371, 0373; 3) 0359, 0364, 0368, 0374, 0375, 0378; 4) 0369, 0376, 0379; 5) 0377; 6) 0380.
- **Frentes independentes**, para trabalhar em paralelo: margem e simulador; evento; compras; orçamento; assistente. A contagem de garrafas é um ticket solto e pequeno. Pontos de contato: o assistente ganha ferramentas de margem e evento só depois que cada uma existir; as ações vêm depois da leitura; e todas mexem nos mesmos catálogos de permissão, no contrato gerado e no menu, então a entrada no `dev-v2` é uma de cada vez.
- `02d` escreve permissões com sublinhado e o código usa hífen; vale o código.
- Ações do dono, só para ligar em uso real: criar a chave no provedor de IA e definir `ASSISTENTE_MASTER_KEY` no servidor; criar o produto do couvert.
- Detalhe para agentes vai para `docs/agents/` (arquivo novo do assistente; margem junto de estoque e salão), sem crescer o `CLAUDE.md`, que está no limite.
