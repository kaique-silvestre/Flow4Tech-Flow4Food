# Cozinha e bar: praças, pedido de preparo, impressão, tela de cozinha e ciclo do item (Fase 9)

Fatia: S-11
Aberta: 2026-12-24
Fechada: em andamento
Tickets: F4-0322..F4-0334

Status: ready-for-agent (decisões do dono aprovadas em 2026-12-24). Itens *(proposta)* foram decididos pelo assistente e valem até o dono vetar. Origem: R12 de `06-roadmap.md` (Fase 9); F6 de `02-features.md`; §Cozinha e bar de `02d` (perfil K e permissões `cozinha:*`, `impressora:gerenciar`); §2b e §Salão e comandas de `02f` (pedido pronto, item recusado, garçom responsável); U11, U7c (Mais, celular) e U10 (Configurações › Cozinha e bar) de `05-ux-design.md`; arquitetura (`04`: eventos alimentam o KDS, SSE, impressão por adaptador); telas `#screen=cozinha`, `#m=mobile&tab=more&sub=kds`, Configurações › Cozinha e bar e o campo "Sai em qual praça" do produto em `prototipos/index.html`, e as quatro formas "por comanda" de `prototipos/cozinha-opcoes.html`. `02c` não traz cozinha no sistema atual (nada a migrar). Spec: F4-0322.

## Problem Statement
Hoje o garçom lança a rodada e o pedido "vai para a cozinha" só no texto da folha: nada chega à cozinha nem ao bar. A casa depende de o garçom levar o papel, gritar o pedido ou mandar mensagem. A cozinha não sabe a ordem de chegada, quanto tempo cada pedido está esperando, nem o que foi cancelado depois de começar; o bar e a cozinha misturam pedidos; o garçom não sabe quando o prato ficou pronto e volta à janela várias vezes; e ninguém mede tempo de preparo. Quem tem impressora na cozinha não tem como imprimir a comanda de preparo pelo sistema. O sistema antigo também não tinha nada disso (`02c`), então não existe hábito a preservar: a primeira versão precisa funcionar com tablet na parede, monitor, celular ou só impressora.

## Solution
Cada unidade passa a ter **praças** (Cozinha, Bar, Copa...) e cada produto diz **em qual praça sai** (ou "não passa pela praça"). Quando o garçom envia uma rodada e a unidade usa a **fila de preparo**, o sistema monta, a partir do evento da rodada, um **pedido de preparo** por praça (itens da mesma rodada e mesma praça), que aparece na **tela de cozinha** em até 2 segundos e, se configurado, sai na **impressora** da praça. Cada item segue o **ciclo** `novo → em preparo → pronto → entregue` (ou cancelado), avançado por pedido inteiro ou item a item, com **Voltar** de um passo. Passou do **tempo-alvo** da unidade, o pedido fica marcado "Atrasado" (borda e palavra, nunca só cor). Quando a praça marca pronto, o **garçom responsável** recebe o aviso na central e no celular; se a praça recusa um item (acabou), o garçom recebe uma Ação. Item cancelado depois de enviado continua riscado no pedido até a praça clicar **Ciente**, e a impressora solta um aviso de cancelamento. O mesmo estado do item aparece como **selo** nas comandas e nas mesas (menor etapa entre os itens), nos contadores do menu e do "Agora" do celular. A tela existe na web (quadro e lista por comanda, modo tela cheia com som) e no celular. Um relatório de **tempos de preparo** fecha o ciclo.

## User Stories
Praças e destino
1. Como dono, quero cadastrar as praças da unidade (Cozinha, Bar, Copa), para separar quem prepara o quê.
2. Como dono, quero dar nome, ordem e ativar ou desativar uma praça sem perder o histórico dela, para reorganizar a casa.
3. Como dono, quero definir em qual praça cada produto sai, no cadastro do produto, para o pedido ir ao lugar certo.
4. Como dono, quero definir a praça padrão de uma categoria, para não configurar produto por produto.
5. Como dono, quero marcar um produto como "não passa pela praça" (água, lata servida pelo garçom), para ele não poluir a fila.
6. Como dono com mais de uma unidade, quero que a praça do produto valha por nome em todas as unidades e que cada unidade ative as suas, para não refazer o cardápio por unidade.
7. Como dono, quero que um produto cuja praça não exista na unidade vá para a praça padrão da unidade, para nenhum item sumir.
8. Como dono, quero que só quem tem `cozinha:configurar-pracas` mexa nas praças e destinos, e que isso fique na auditoria, para controlar a operação.

Configuração da unidade
9. Como dono, quero ligar ou desligar a fila de preparo por unidade, para a casa sem cozinha não ver nada disso.
10. Como dono, quero definir o tempo-alvo de preparo (padrão 15 min), para saber o que está atrasado.
11. Como dono, quero escolher as etapas usadas (completa: novo, em preparo, pronto, entregue; curta: novo, pronto, entregue), para casas que não marcam "começar".
12. Como dono, quero escolher se o pedido imprime na praça automaticamente, só sob pedido ou nunca, para usar ou não impressora.
13. Como dono, quero que essas opções sigam as configurações em camadas (organização, unidade, trava, histórico), para manter o padrão do sistema.
14. Como pessoa na tela da cozinha de uma unidade sem fila, quero ver a explicação e o atalho para as configurações, para entender por que está vazia.

Pedido de preparo
15. Como cozinheiro, quero que a rodada enviada pelo garçom apareça na minha tela em até 2 segundos, para começar logo.
16. Como cozinheiro, quero ver num pedido a comanda (número e nome ou mesa), o garçom, a hora, o tempo desde o envio e os itens com quantidade, opções, observação e assento, para preparar certo.
17. Como cozinheiro, quero que cada praça só receba os itens dela, e que uma rodada com itens de cozinha e bar vire dois pedidos, para não misturar.
18. Como cozinheiro, quero os pedidos do mais antigo para o mais novo, com os atrasados destacados por borda e palavra, para priorizar.
19. Como garçom, quero que desfazer a rodada dentro da janela tire o pedido da fila antes que a praça comece, para não desperdiçar.
20. Como garçom, quero que mudar a quantidade de um item enviado apareça no pedido, marcado como alterado, para a praça perceber.
21. Como garçom, quero que transferir itens ou trocar a mesa atualize a comanda e a mesa mostradas no pedido, para entregar no lugar certo.
22. Como dono, quero que cortesia e brinde também vão à praça (são preparados), para o ciclo não ter exceção.
23. Como dono, quero que um evento entregue duas vezes nunca crie pedido duplicado, para a cozinha não fazer dois pratos.

Ciclo do item
24. Como cozinheiro, quero tocar **Começar** para pôr o pedido inteiro em preparo, para o salão saber que já está sendo feito.
25. Como cozinheiro, quero tocar um item para avançar só ele, para pedidos com pratos de tempos diferentes.
26. Como cozinheiro, quero **Marcar pronto** o pedido inteiro, para avisar o garçom de uma vez.
27. Como cozinheiro, quero **Voltar** um passo quando toquei errado, para corrigir sem pedir ao gerente.
28. Como garçom, quero marcar **Entregue** quando levo à mesa, para o pedido sair da fila.
29. Como dono, quero que cada passo grave quem, quando e de que etapa para qual, para medir e auditar.
30. Como cozinheiro em rede instável, quero que meu toque não se perca nem conte duas vezes, para confiar na tela.
31. Como cozinheiro, quero que dois toques simultâneos (eu e o colega) no mesmo item não quebrem a etapa, para a fila não ficar inconsistente.
32. Como gerente, quero que o servidor recuse a ação de quem não tem a permissão da etapa, para separar funções.
33. Como garçom (só `cozinha:ver-fila`), quero acompanhar a fila e marcar Entregue, sem os botões de preparo, para ver sem mexer.

Cancelamento, recusa e reenvio
34. Como cozinheiro, quero que item cancelado depois de enviado fique riscado com "Cancelado" até eu clicar **Ciente**, para não perder a mudança.
35. Como cozinheiro, quero que a impressora da praça solte um aviso de cancelamento do item, quando a praça imprime, para quem trabalha pelo papel.
36. Como cozinheiro, quero **Recusar** um item com motivo (acabou, problema), para o garçom resolver com o cliente.
37. Como cozinheiro, quero, ao recusar por falta, marcar o produto como "acabou" na unidade se eu tiver a permissão do cardápio, para ninguém lançar de novo.
38. Como garçom, quero receber uma Ação "Item recusado" na central e no celular, com o link da comanda, para avisar o cliente.
39. Como garçom ou caixa, quero **Reenviar** o pedido à praça (`cozinha:reenviar-pedido`), para quando o papel se perdeu ou a tela não mostrou.
40. Como dono, quero que o reenvio fique marcado no pedido e no papel como "REENVIO", para a praça não fazer duas vezes.

Aviso ao garçom
41. Como garçom, quero ser avisado quando o pedido da minha comanda ficar pronto (todos os itens dele numa praça), para buscar na hora.
42. Como garçom, quero que o aviso de pronto suma quando eu marcar Entregue, para a central não acumular.
43. Como garçom de outra comanda, quero não receber avisos das comandas dos outros, para não ser interrompido.
44. Como dono, quero que o aviso de pronto vá ao garçom responsável da comanda sem configuração, e que trocar o garçom mude o destinatário dos próximos avisos, para seguir quem atende.

Selo e contadores no salão
45. Como garçom, quero ver no cartão da comanda o selo da etapa da cozinha (em preparo, pronto, entregue), que é a menor etapa entre os itens, para saber como está sem abrir.
46. Como garçom, quero o mesmo selo no detalhe da comanda por item e no detalhe da mesa, para responder ao cliente.
47. Como garçom, quero ordenar os cartões por "cozinha primeiro", para ver o que está pronto.
48. Como gerente, quero a contagem de pedidos não prontos no menu "Cozinha e bar", para acompanhar.
49. Como pessoa no celular, quero o cartão "Pedidos na cozinha e bar" no "Agora" (quantos atrasados, quantos prontos esperando), para agir rápido.
50. Como gerente, quero ver no painel de atenção quantos pedidos passaram do tempo-alvo, para intervir.
51. Como garçom, quero que o selo e os contadores se atualizem sozinhos, sem recarregar, para confiar no que vejo.

Tela de cozinha (web)
52. Como cozinheiro, quero o quadro com colunas Novos, Em preparo e Prontos para servir, com filtro por praça e contagem, para ver tudo de relance.
53. Como cozinheiro com tablet na parede, quero a lista por comanda (linha da comanda, painel com itens para avançar um por um), para trabalhar por comanda.
54. Como cozinheiro, quero que a praça escolhida fique lembrada no aparelho, para abrir já na minha praça.
55. Como cozinheiro, quero um modo tela cheia com letra maior para monitor, para ler de longe.
56. Como cozinheiro, quero um som curto quando chega pedido novo (desligável no aparelho), para não precisar olhar.
57. Como cozinheiro, quero que tudo funcione por toque, sem depender de passar o mouse, para usar com luva ou mão suja.
58. Como pessoa em "Todas as unidades", quero que a tela peça para escolher uma unidade, para a fila ser de um lugar.
59. Como pessoa sem `cozinha:ver-fila`, quero não ver o menu nem a rota, para manter o escopo.
60. Como cozinheiro, quero que a tela reconecte sozinha e recarregue o que perdeu depois de uma queda, para não perder pedido.

Celular
61. Como cozinheiro no celular, quero chips de praça e abas Novos, Em preparo e Prontos com contagem e botões de largura total, para usar com uma mão.
62. Como perfil Cozinha e bar (sem `comanda:ver`), quero abrir o app direto na fila de preparo, para não navegar.
63. Como garçom, quero achar "Cozinha e bar" em Mais › Telas com o selo de pedidos na fila, para acompanhar.
64. Como pessoa no celular, quero que as ações entrem na fila de ações do PWA com id do cliente, para a rede ruim não duplicar nem perder.

Impressão
65. Como dono, quero cadastrar impressoras da unidade (nome, largura 58 ou 80 mm, praças que atende), para direcionar o papel.
66. Como dono, quero transformar um computador ou tablet da cozinha em **estação de impressão** (uma tela do app que fica aberta e imprime sozinha), para usar a impressora que já está instalada nele, sem instalar programa.
67. Como dono, quero ver se a estação está conectada e quando imprimiu por último, para saber se o papel está saindo.
68. Como cozinheiro, quero o papel do pedido com número da comanda, mesa ou nome, garçom, hora, praça e itens com opções e observação em letra grande, para ler rápido.
69. Como dono, quero que um pedido nunca saia duas vezes por causa de reconexão, e que o reenvio saia marcado como reenvio, para não dobrar o preparo.
70. Como dono, quero que o trabalho de impressão não confirmado em 1 minuto vire alerta na tela da cozinha e Ação ao gerente, para alguém ir ver a impressora.
71. Como dono, quero imprimir um pedido sob pedido quando a unidade está em "manual", para economizar papel.
72. Como dono, quero que só `impressora:gerenciar` cadastre impressoras, auditado, para ninguém desviar o papel.

Tempos e relatório
73. Como dono, quero o tempo médio e o p90 de preparo por praça e por produto num período, para ajustar equipe e cardápio.
74. Como dono, quero o percentual de pedidos dentro do tempo-alvo por praça e faixa de horário, para ver os picos.
75. Como dono, quero o tempo entre pronto e entregue (espera do garçom), para ver gargalo no salão.
76. Como gerente, quero exportar esse relatório em CSV, para analisar fora.

Plataforma e segurança
77. Como plataforma, quero que nenhum pedido, praça, impressora ou estação de uma organização apareça para outra (RLS), para manter o isolamento.
78. Como plataforma, quero que a estação de impressão só receba trabalhos da sua unidade e se identifique por sessão autenticada, para nenhum papel sair na casa errada.
79. Como plataforma, quero que a tela da cozinha não carregue valores da comanda, para quem só tem `cozinha:ver-fila` não ver dinheiro.
80. Como plataforma, quero que a cozinha não degrade o lançamento do garçom (o pedido nasce por evento, fora da transação da rodada), para o salão manter a meta de latência.

## Implementation Decisions
Reaproveitamento (parte do que existe; nada é refeito)
- **Comandas**: rodadas com id do cliente (`GestaoDeRodadas`), itens com produto, quantidade, opções, observação, assento e tipo (`ItemDaComanda`), garçom da comanda, janela de desfazer, eventos no outbox (`RodadaEnviada`, `RodadaDesfeita`, `ItemAlterado`, `ItemCancelado`, `ItensTransferidos`, `ComandaTransferida`, `ComandaCancelada`, `ComandaFechada`, `ComandaJuntada`). **Os eventos não levam as linhas** (`RodadaEnviada` só tem a contagem): a cozinha lê os itens por contrato novo de Application de `Comandas` (prefactor), nunca pela tabela.
- **Outbox e consumidor idempotente** (ADR-003, `IdempotentConsumer`), **SSE** (helper `Sse` + `FluxoOptions`, padrão de `/comandas/fluxo`: varredura, `resync` na conexão, revalidação da sessão e da permissão, batimento), **central de avisos** (ADR-027, `IAvisos` com `SomenteUsuario` para o garçom responsável), **fila de ações do PWA** (ADR-015), **configurações em camadas** (ADR-013), **catálogos de permissão** e perfis modelo (`ModelosDePerfil`), **marcar indisponível** do cardápio, **texto de comprovante** de largura fixa (`Comprovante.Texto`) como modelo do papel da praça, e a **ferramenta de carga** (`backend/tools/Carga`).

Módulo e dependências
- **Módulo novo `Cozinha`** (`Domain`, `Application`, `Infrastructure`, `Interface`), já previsto no mapa de `04-arquitetura.md`. Arestas novas em `modules.dependencies.json`: `"Cozinha": ["Comandas", "Cardapio", "Notificacoes"]` e `Relatorios -> Cozinha` (relatório de tempos). `Comandas` **não** passa a conhecer `Cozinha` (sem ciclo): o selo da etapa é composto no front a partir da API da cozinha e o fluxo da cozinha. *(proposta)*
- **Fonte única da etapa**: a tabela de itens de preparo de `Cozinha`, um registro por item da comanda (mesmo id do item). O selo das comandas, o quadro, o celular e o relatório leem dela; nada é duplicado em `Comandas`.

Praças e destino
- `pracas` por organização (nome, ordem, ativa) e `pracas_da_unidade` (praça ativa na unidade, praça padrão da unidade). Destino: `destinos_de_preparo` com produto → praça ou "não passa pela praça", e categoria → praça padrão; resolução pura em `Cozinha.Domain`: produto > categoria (subindo ao pai) > praça padrão da unidade. Um produto tem **uma** praça na primeira versão (decisão 2). A rota do destino é da cozinha; o formulário do produto no front a chama (campo "Sai em qual praça").
- Configurações (`[SettingsCatalog]` de `Cozinha`): `cozinha.fila-de-preparo` (bool, padrão desligado em organização nova e ligado no seed de demonstração), `cozinha.tempo-alvo-minutos` (1..120, padrão 15), `cozinha.etapas` (`completa|curta`, padrão completa), `cozinha.impressao` (`automatica|manual|nao`, padrão nao), `cozinha.confirmacao-impressao-segundos` (padrão 60).

Pedido de preparo por evento
- Consumidor de `RodadaEnviada` (idempotente pela chave do evento): se a unidade usa fila, lê os itens da rodada pelo contrato de `Comandas`, resolve a praça de cada item e grava um **pedido de preparo** por (rodada, praça) e seus **itens de preparo** na etapa `novo`, com cópias (nome, opções, observação, assento, quantidade, número e identificação da comanda, mesa, garçom) para a tela não depender de outra leitura. Itens "não passa pela praça" nascem já `entregue` (não aparecem na fila nem prendem o selo). Unidade sem fila: nada é gravado.
- Consumidores dos demais eventos: `RodadaDesfeita` apaga o pedido ainda `novo` (já começado vira cancelamento com Ciente); `ItemAlterado` atualiza a quantidade e marca "alterado"; `ItemCancelado` e `ComandaCancelada` marcam o item `cancelado` com `ciente = false`; `ItensTransferidos`, `ComandaTransferida`, `ComandaJuntada` atualizam comanda e mesa exibidas; `ComandaFechada` não muda a etapa (comanda paga com item não entregue continua na fila até Entregue ou Ciente) *(proposta)*.
- O pedido nasce **fora** da transação da rodada (outbox), então o lançamento do garçom não fica mais lento; meta: p95 do envio da rodada até o pedido na tela < 2 s. O intervalo do despachante e da varredura do fluxo é ajustado (configuração, não código) se a medição pedir.

Ciclo do item
- Máquina de estados pura em `Cozinha.Domain`, com as etapas da configuração: `novo → em_preparo → pronto → entregue`; `cancelado` vem só do evento da comanda; `recusado` vem da praça. Transições por pedido (todos os itens não terminados) ou por item; **Voltar** desfaz um passo (`pronto → em_preparo`, `em_preparo → novo`, `entregue → pronto` só nos primeiros 5 minutos). Etapas `curta` pulam `em_preparo`.
- Cada transição grava `transicoes_de_preparo` (append-only: item, de, para, quem, quando, id da ação do cliente) e o instante da etapa no item; auditoria (`IAuditLog`) na mesma unidade de trabalho. Concorrência: trava do item `FOR UPDATE` e transição condicional à etapa de origem enviada pelo cliente; repetir o mesmo id de ação devolve o resultado já gravado (ADR-015); etapa diferente da esperada responde 409 com a etapa atual.
- Permissões (código kebab-case): `cozinha:ver-fila`, `cozinha:marcar-preparo` (Começar, Voltar de em preparo), `cozinha:marcar-pronto` (Pronto, Voltar de pronto, Recusar), `cozinha:marcar-entregue` (nova, decisão 3), `cozinha:reenviar-pedido`, `cozinha:configurar-pracas` [A], `impressora:gerenciar` [A]. Perfil modelo **Cozinha e bar** (K) entra em `ModelosDePerfil` com a coluna K de `02d`; as permissões novas vão aos perfis modelo pela matriz de `02d`, e aos perfis já existentes das organizações só por ação explícita do dono (lição F4-0209).
- A tela da cozinha nunca recebe valor em dinheiro: o contrato de leitura dos itens para a cozinha não tem preço.

Cancelamento, recusa e reenvio
- Item cancelado depois de enviado: fica no pedido riscado até **Ciente** (`cozinha:ver-fila` basta; auditado). Cancelar item continua exigindo `comanda:cancelar-item` em `Comandas`, sem mudança *(proposta: não criar permissão nova de cancelar após envio; a praça é avisada pela tela, pelo papel e pelo Ciente)*.
- **Recusar** item (motivo: acabou | problema | outro, texto curto): etapa `recusado`, Ação "Item recusado na cozinha" ao garçom responsável (`IAvisos`, `SomenteUsuario`), e, com `cardapio:marcar-indisponivel` e motivo "acabou", marca o produto indisponível na unidade pelo contrato do `Cardapio`. O garçom resolve cancelando o item (o cancelamento resolve a Ação) ou trocando-o.
- **Reenviar** (`cozinha:reenviar-pedido`): reabre o pedido não pronto na tela (volta ao topo marcado "Reenvio") e gera trabalho de impressão marcado "REENVIO"; auditado.

Aviso ao garçom
- Tipos novos no catálogo `TiposDeAviso`: `cozinha.pedido-pronto` (Aviso, info, área Salão, link da comanda) e `cozinha.item-recusado` (Ação, atenção). Destinatário: o garçom da comanda (`SomenteUsuario`), que precisa ter `comanda:ver` (permissão do tipo). Pronto é por pedido (todos os itens do pedido prontos); Entregue resolve; trocar o garçom (`comanda:trocar-garcom`) vale para os avisos seguintes (a cópia do garçom no pedido é atualizada pelo evento de troca, se existir; senão é lida no momento do aviso pelo contrato) *(proposta)*. Push no navegador continua fora (decisão 8 da S-10): o celular recebe pela central e pelo fluxo.

Tempo real
- Fluxo SSE `/cozinha/fluxo?praca=` (`cozinha:ver-fila`), no padrão de `/comandas/fluxo`: `resync` com a versão da fila na conexão, evento `pedido` com id e versão do pedido alterado, revalidação de sessão e permissão, batimento. O front recarrega o pedido de versão menor. O selo das comandas e os contadores usam o mesmo fluxo (resumo por comanda).

Impressão
- `impressoras` (unidade, nome, largura 58|80 mm, praças atendidas, ativa) e `trabalhos_de_impressao` (pedido, impressora, tipo pedido|cancelamento|reenvio, conteúdo em texto de largura fixa gerado no servidor, estado `pendente → entregue → confirmado | falhou`, tentativas). Geração do conteúdo é regra pura (`Cozinha.Domain`), no estilo de `Comprovante.Texto`, letra dupla nos itens via marcação simples que a estação traduz.
- **Primeiro adaptador: estação de impressão no navegador** (decisão 4): rota do app `/gestao/cozinha/estacao` aberta num computador ou tablet ligado à impressora; assina o fluxo de trabalhos da unidade com a sessão de uma pessoa com `cozinha:ver-fila` e a impressora escolhida no aparelho, imprime pelo diálogo do navegador (em quiosque, Chrome com impressão silenciosa) e confirma cada trabalho por id (idempotente: confirmar duas vezes não reimprime). Trabalho não confirmado no prazo vira alerta na tela da cozinha e Ação ao gerente (`cozinha.impressao-falhou`, gravidade atenção). A porta `IImpressoraDePreparo` fica pronta para um segundo adaptador (impressora de rede ESC/POS via agente local, ou impressora que busca o trabalho na nuvem) em ADR próprio, sem mudar o resto.
- ADR novo "Cozinha: pedido de preparo por evento, etapa única do item e impressão por estação".

Relatório de tempos
- Leitura em `Relatorios` sobre o contrato de `Cozinha` (`IConsultaDeTemposDePreparo`): por praça, produto e faixa horária no período (até 92 dias), tempo de espera (envio → começar), de preparo (envio → pronto), de entrega (pronto → entregue), média e p90, % dentro do alvo; CSV pelo exportador existente. Permissão nova `relatorio:ver-cozinha` (dono, gerente) *(proposta)*.

Front
- **Web** (`/gestao/cozinha`): quadro (U11: Novos, Em preparo, Prontos para servir; filtro de praça com contagem; resumo de atrasados) e **lista por comanda** (opção A de `cozinha-opcoes.html`: linha da comanda com botão que avança a comanda toda e painel para item a item), alternadas por um seletor lembrado no aparelho; modo tela cheia com letra maior e som de pedido novo; estado "unidade não usa fila" e "escolha uma unidade". Configurações › Cozinha e bar (praças, impressoras, opções). Campo "Sai em qual praça" no produto e praça padrão na categoria.
- **Celular** (`/salao/mais` › Cozinha e bar): chips de praça, abas por etapa, cartões grandes com botão de largura total, Ciente; perfil sem `comanda:ver` e com `cozinha:ver-fila` abre direto na fila; ações pela fila do PWA.
- **Salão**: selo da etapa no cartão, no detalhe (por item) e na mesa; ordenação "cozinha primeiro"; contagem no menu; cartão "Pedidos na cozinha e bar" no "Agora"; atrasados no painel de atenção. Visual só pelos protótipos; telas novas carregadas sob demanda dentro do orçamento de bundle.

Transversal
- Toda rota com `.RequireSession()`, `.RequirePermission(...)`, `.WithName(...)`, resposta tipada; contrato regenerado no mesmo ticket. Toda mudança de estado audita na mesma unidade de trabalho. Tempo por `IClock` (os relógios da tela usam o instante do servidor mais o desvio medido), ids UUID v7, migrações novas com RLS desde a criação, nenhuma aplicada editada. Toda permissão nova entra nos catálogos de permissão, auditoria, rótulos do front e perfis modelo no mesmo ticket que a usa.
- Tabelas novas da cozinha entram na varredura do `DoisTenantsEndpointsTests` e nos testes de arquitetura de RLS; se o arquivamento da S-10 (F4-0318) já estiver no dev-v2, entram na lista de "vendas operacionais" junto das comandas.

## Conferência contra o dev-v2 (2026-12-26, fim da Fase 7)
Vale sobre o texto acima quando os dois diferem. As decisões do dono não mudaram.
- **IDs e migrações:** F4-0323..F4-0334 continuam livres (os usados depois são F4-0335..F4-0351) e o bloco 0700..0819 também (a última migração é a 0650). ADR novo da cozinha: 039.
- **Transferir muda a rodada:** `MoverItensAsync` leva os itens para uma **cópia** da rodada na comanda de destino, com outro id. Se a cozinha ler a rodada depois da transferência, os itens não estão mais nela. O outbox também não garante ordem (retentativa e despachantes simultâneos). Por isso os consumidores **reconciliam pelo id do item**, lendo a comanda pelo contrato `ILeituraParaPreparo`, e nunca presumem que `RodadaEnviada` chegou antes.
- **Dois eventos com o mesmo nome:** `ComandaTransferida` e `ItensTransferidos` publicam `comanda.transferida`; o consumidor distingue pelos campos (`ItemIds`). `ComandaJuntada` não traz os ids dos itens: ler a comanda de destino.
- **Observação:** `ItemAlterado` sai também quando só a observação muda, mas o evento só leva as quantidades: o pedido compara com a leitura do contrato.
- **Sem evento:** trocar o garçom e renomear a comanda não publicam evento. O nome e o garçom do pedido são lidos pelo contrato na hora de mostrar e de avisar.
- **Categoria fora do contrato de `Comandas`:** pertence ao cardápio; `Cozinha` a lê pelo contrato de `Cardapio` (aresta já declarada).
- **Arquivamento mensal já existe** (F4-0318, F4-0319) e deixa de ser opcional: tabela da cozinha com FK para `comandas`, `rodadas` ou `itens_comanda` impediria apagar o mês. As tabelas da cozinha guardam esses ids **sem FK** até entrarem no arquivamento e na restauração (funções SQL em migração nova e listas de `ArquivamentoMensal`), no F4-0334.
- **Central de avisos:** `ResolverAsync` só resolve Ações, não Avisos, então "pronto" não sumiria no Entregue; e toda Ação manda e-mail, o que não serve para item recusado no meio do serviço. O F4-0329 acrescenta à central resolver Avisos pelo fato e tipo sem e-mail.
- **Prefixo de rota:** `/cozinha` é da API. Entra em `vite.config.ts`, `vercel.json` e nos dois Caddyfiles, e nenhuma tela pode usá-lo: a estação fica em `/gestao/cozinha/estacao`.
- **Permissões no front:** `cozinha:` e `impressora:` entram em `PermissoesDoUsuarioEndpoints.Prefixos` e na expressão fechada de `PagamentosEndpointsTests` (teste de integração, só reprova no CI).
- **Área que a Control Tower liga e desliga:** `cozinha` entra em `CatalogoDeFuncionalidades`, e a tela a declara em `funcionalidade`.
- **Menu:** um ícone próprio (`menu-cozinha`), sem repetir (F4-0339).
- **Isolamento por contrato:** toda rota nova é declarada em `IsolamentoPorContrato.cs`, com semente nas duas organizações.

## Decisões do dono
Decididas pelo dono em 2026-12-24: as oito recomendações abaixo foram aprovadas como estão.
1. **Unidade do pedido de preparo.** Recomendação: um pedido por (rodada, praça), não "mesmo minuto" como no protótipo; a rodada já é o envio do garçom e não depende de relógio.
2. **Praças por produto.** Recomendação: uma praça por produto (com padrão por categoria e "não passa pela praça"); várias praças por produto (prato montado em duas praças) fica para quando um cliente pedir.
3. **Quem marca Entregue.** Recomendação: permissão nova `cozinha:marcar-entregue` (dono, gerente, garçom, caixa, cozinha), resolvendo o ponto aberto 1 de U11; garçom continua sem os botões de preparo.
4. **Impressão na primeira versão.** Recomendação: estação de impressão no navegador (qualquer impressora instalada no computador ou tablet da cozinha, Chrome em modo quiosque), sem programa a instalar; agente local ESC/POS ou impressora em nuvem só com ADR próprio quando um cliente exigir. O dono escolhe o hardware do piloto.
5. **Tela padrão da cozinha.** Recomendação: quadro do `index.html` (U11) como padrão e a lista por comanda (opção A de `cozinha-opcoes.html`) como alternativa lembrada por aparelho; opções B, C e D e as visões "por mesa" e "tickets" ficam fora.
6. **Cancelamento depois de enviado.** Recomendação: sem permissão nova; continua `comanda:cancelar-item`, e o item fica riscado até a praça clicar Ciente (ponto aberto 2 de U11), com papel de cancelamento quando a praça imprime.
7. **Etapas e fila por unidade.** Recomendação: fila desligada por padrão em organização nova (liga em Configurações › Cozinha e bar), etapas `completa` por padrão com opção `curta`, tempo-alvo 15 min, impressão desligada por padrão.
8. **Avisos ao garçom.** Recomendação: "Pedido pronto" (Aviso) e "Item recusado" (Ação) só ao garçom responsável, pela central e pelo fluxo; push no navegador continua fora até a decisão sobre push da central.

## Testing Decisions
- **Bom teste** olha só comportamento externo: o que a rota responde, o que o fluxo empurra, a etapa gravada depois do evento, o texto do papel; nunca a classe interna.
- **Seams**, do mais alto para o mais baixo, sem criar novos onde há um existente:
  1. **Rota HTTP autenticada contra PostgreSQL real** (`*EndpointsTests` + `*EndpointsDatabase`, `DoisTenantsEndpointsTests`): todo ticket de back. Cada rota nova com permitido, negado e outra organização; a varredura de tabelas inclui as novas.
  2. **Caminho real do outbox** (prior art `tests/Outbox` e os consumidores da S-06/S-10): rodada enviada vira pedido; desfazer, alterar, cancelar e transferir atualizam; reentrega duplicada não duplica; unidade sem fila não grava nada.
  3. **Regras puras em unitário com FsCheck**: resolução da praça (produto > categoria > padrão), máquina de estados (nenhuma sequência de transições válidas sai do conjunto de etapas; Voltar inverte Avançar), selo da comanda = menor etapa, texto do papel (largura nunca passa de 32/48 colunas, nenhum item omitido), estatística de tempos (média, p90, % no alvo).
  4. **Front**: componente e estado (Vitest + Testing Library), axe nas telas novas, e2e só do caminho crítico (garçom envia rodada → aparece no quadro → Começar → Pronto → garçom vê o aviso e o selo → Entregue).
- **Concorrência**: dois toques simultâneos no mesmo item (um vence, o outro recebe 409 com a etapa atual); Começar do pedido concorrente com cancelamento do item; confirmação de impressão repetida.
- **Critério de saída (testes `R12_`)**: a ferramenta de carga simula um serviço de 3 horas numa unidade com 3 praças (300 itens por hora, 40% bar) e mede p95 do envio da rodada até o pedido no fluxo < 2 s, nenhum pedido perdido nem duplicado com reentrega forçada, nenhum trabalho de impressão duplicado com estação reconectando, e o lançamento do garçom mantém a meta de latência do salão.
- **Isolamento**: toda tabela nova nos testes de RLS; o fluxo e a estação de impressão nunca recebem pedido de outra organização nem de outra unidade.
- Por ticket roda só a área alterada (memória "testes por área"); suíte completa e CI no ticket de fechamento e nos tickets de trava e isolamento (ciclo do item, impressão).

## Out of Scope
Várias praças por produto e roteamento por horário; agente local ESC/POS, impressão Bluetooth e impressora em nuvem (só a porta fica pronta); push no navegador; chamar garçom por som ou pager físico; prioridade manual e reordenação da fila; tempo-alvo por produto; previsão de tempo para o cliente; cardápio digital e pedido do cliente pela mesa (QR); delivery e integrações de marketplace; baixa de estoque na praça (a baixa continua no fechamento da comanda, ADR-023) e perdas da praça além da tela de baixa existente; as visões B, C e D de `cozinha-opcoes.html` e as visões "por mesa" e "tickets"; fiscal (Fase 10).

## Further Notes
- IDs: F4-0322 é a spec; os tickets são F4-0323..F4-0334.
- A S-10 (F4-0297..F4-0321, migrações 0411..0659) está em implementação em paralelo; esta fatia não depende dela, exceto o arquivamento (ver "Conferência contra o dev-v2").
- ADR novo esperado: pedido de preparo por evento, etapa única do item e impressão por estação (F4-0325, emendado em F4-0331).
- Detalhe para agentes vai para `docs/agents/cozinha.md` (novo) e uma linha no índice do `CLAUDE.md` (dentro do limite do `ClaudeMdSizeTests`).
- Ondas (paralelo por `Blocked by`): 1) 0323 (prefactor); 2) 0324; 3) 0325; 4) 0326, 0331; 5) 0327, 0328, 0329, 0330, 0332, 0333; 6) 0334. Nenhum espera decisão do dono (aprovadas em 2026-12-24). Ações do dono só para o piloto: escolher a impressora e o computador ou tablet da estação (0331) e ligar a fila de preparo na unidade (configuração, 0324).
- Migrações reservadas (10 por ticket, a partir de 0700): F4-0323 0700..0709; F4-0324 0710..0719; F4-0325 0720..0729; F4-0326 0730..0739; F4-0327 0740..0749; F4-0328 0750..0759; F4-0329 0760..0769; F4-0330 0770..0779; F4-0331 0780..0789; F4-0332 0790..0799; F4-0333 0800..0809; F4-0334 0810..0819.
