# Estoque e compras (Fase 3)

Fatia: S-06
Aberta: 2026-12-08
Fechada: em andamento
Tickets: a registrar em `docs/tickets.md` quando cada um abrir

Status: ready-for-agent. Itens *(proposta)* foram decididos pelo assistente e valem até o dono vetar. Origem: R6 de `06-roadmap.md`, F2.6 a F2.9 e F3 de `02-features.md`, `02d` (permissões), `02f` (avisos), `03-seguranca.md` S10.

## Problem Statement
O restaurante vende no sistema novo, mas não sabe o que tem na cozinha e no bar. O que acabou só é descoberto na hora do pedido, o "acabou" é marcado na mão, a compra é anotada fora do sistema, a nota do fornecedor é digitada (ou não), ninguém sabe quanto custa cada prato e a perda some sem registro.

## Solution
O dono cadastra insumos e fornecedores, registra ou importa compras (inclusive pela NF-e), e o estoque se move sozinho: o lançamento na comanda reserva o que a ficha técnica consome e o fechamento dá a baixa. Todo movimento é imutável e explica o saldo. O sistema avisa quando um insumo cruza o limite, mostra quantas unidades de cada produto ainda dá para fazer, tira do cardápio o que não dá, e permite contar, ajustar, transferir e importar o saldo inicial por planilha.

## User Stories
Insumos e fornecedores
1. Como estoquista, quero cadastrar um insumo com unidade base e categoria, para controlá-lo.
2. Como estoquista, quero definir embalagens e conversões (caixa com 12, fardo, kg para g), para lançar na unidade em que compro.
3. Como estoquista, quero informar o código de barras do insumo, para achá-lo lendo a embalagem.
4. Como estoquista, quero manter um insumo sem controle de estoque, para não contar itens de baixo valor.
5. Como estoquista, quero desativar um insumo sem apagar seu histórico.
6. Como comprador, quero cadastrar fornecedores com CNPJ, contato e insumos fornecidos.
7. Como comprador, quero ver o histórico de compras e de preços por fornecedor e por insumo, para negociar.

Movimentos e saldo
8. Como estoquista, quero ver saldo atual, reservado e disponível por insumo e unidade.
9. Como estoquista, quero um extrato por insumo com quem moveu, quando, por quê e o saldo após.
10. Como gerente, quero que nenhum movimento seja editado ou apagado, e que correção seja estorno com motivo.
11. Como estoquista, quero registrar entrada manual com motivo.
12. Como dono, quero que o saldo seja verificado automaticamente contra a soma dos movimentos e avisar divergência.
13. Como dono, quero escolher se o estoque pode ficar negativo ou se o lançamento é bloqueado.
14. Como garçom, quero uma mensagem clara quando o lançamento é bloqueado por falta de estoque, inclusive se ele veio da fila offline.
15. Como garçom, quero que cancelar um item libere a reserva, para o saldo não ficar preso.
16. Como gerente, quero que o estorno de um item já baixado devolva ao estoque.
17. Como caixa, quero que transferir, juntar, separar e dividir comandas não duplique nem perca reserva.
18. Como gerente, quero que cortesia e brinde consumam estoque e apareçam separados nos relatórios.

Ficha técnica
19. Como dono, quero montar a ficha técnica de um produto com insumos, quantidades e rendimento.
20. Como dono, quero usar uma sub-receita (molho, massa) dentro de outra ficha.
21. Como dono, quero que opções e adicionais também consumam insumos.
22. Como dono, quero que a venda guarde a ficha e o custo daquele momento, para o histórico não mudar.
23. Como dono, quero ver o custo e a margem de cada produto e ser avisado de margem baixa.
24. Como garçom, quero ver quantas unidades ainda dá para produzir, ou "sem ficha".
25. Como dono, quero que o produto fique indisponível sozinho quando um insumo da ficha zerar, e volte quando houver reposição, sem desfazer um "acabou" marcado na mão.
26. Como dono, quero vender produtos sem ficha normalmente, porque a ficha é opcional.

Alertas
27. Como estoquista, quero ser avisado em até 5 segundos quando um insumo cruzar o limite.
28. Como dono, quero uma regra geral de limite por unidade e regra própria por insumo (valor fixo ou porcentagem), com histórico.
29. Como estoquista, quero um aviso só por queda, que só volte após reposição, para não ter ruído.
30. Como estoquista, quero silenciar um insumo.

Compras e NF-e
31. Como comprador, quero registrar compra à vista, agendada ou a prazo.
32. Como estoquista, quero receber total ou parcialmente e informar divergência.
33. Como gerente, quero cancelar uma compra não recebida e estornar uma recebida, revertendo estoque e custo médio.
34. Como comprador, quero enviar o XML da NF-e e ter fornecedor e itens reconhecidos.
35. Como comprador, quero conferir e corrigir o casamento dos itens antes de confirmar, e que o sistema lembre a escolha.
36. Como comprador, quero ser impedido de importar a mesma nota duas vezes.
37. Como dono, quero que um arquivo malformado ou malicioso seja recusado sem efeito.

Inventário, perdas, transferência, carga inicial
38. Como estoquista, quero contar o estoque (às cegas) pelo celular e comparar com o saldo.
39. Como gerente, quero aprovar divergências antes do ajuste, e não aprovar a minha própria contagem.
40. Como cozinheiro, quero registrar perda ou quebra com motivo.
41. Como gerente, quero registrar consumo interno de insumo ou de produto com ficha, com consumidor opcional e limite diário, e estorná-lo.
42. Como estoquista, quero transferir insumos entre unidades, saindo de uma e entrando na outra de uma vez.
43. Como dono, quero importar insumos, fornecedores e saldos iniciais por planilha, com prévia e erros por linha.

Acesso
44. Como dono, quero que custo, valor em estoque e preço de compra só apareçam para quem tem a permissão.
45. Como dono, quero um perfil de estoquista de fábrica.
46. Como dono, quero que cada ação seja auditada e que uma organização nunca veja dados de outra.

## Implementation Decisions
- **Dois módulos novos.** `Estoque` (insumos, conversões, movimentos, saldo, reserva, ficha técnica, inventário, alertas, transferência) e `Compras` (fornecedores, compras, NF-e). Arestas novas: Compras usa Estoque; Comandas usa Estoque; Estoque usa Cardapio. Sem ciclo: o Cardapio não conhece o Estoque.
- **Reserva síncrona, na mesma unidade de trabalho do lançamento.** Evento assíncrono deixaria duas comandas venderem a mesma última unidade. O saldo materializado do insumo é travado na transação, em ordem estável de insumo para evitar deadlock.
- **Momento da baixa** *(proposta)*: o lançamento reserva e o fechamento converte em saída por venda (F3.12). O R6 diz "reserva e baixa no lançamento"; lido assim.
- **Disponibilidade e alertas** saem de eventos pelo outbox; o alerta nasce na transição, com job de reconciliação como rede de segurança. Entrega no app pelo fluxo SSE existente.
- **Movimentos append-only** (sem UPDATE nem DELETE para o usuário da aplicação), com chave de idempotência e saldo após. Saldo materializado atualizado na mesma transação. RLS em todas as tabelas.
- **Quantidade** em decimal exato na unidade base do insumo; conversão só na entrada e na exibição; nunca ponto flutuante.
- **Custo** *(proposta)*: guardar quantidade e valor total em centavos por insumo e unidade; o custo médio é a razão, calculada na leitura, com uma única regra de arredondamento. Um grama custa menos de um centavo, então não se guarda custo unitário em centavos.
- **Estoque negativo** *(proposta)*: permitido por padrão, com aviso crítico, para não travar a venda no pico; bloqueio é configuração em camadas.
- **Limite percentual** *(proposta)*: sobre um "estoque ideal" opcional no insumo; sem ideal, vale só o mínimo fixo. Era ponto em aberto em `02`.
- **Ficha congelada:** o item da comanda guarda os consumos e o custo calculados no lançamento. Sub-receita sem ciclo, validada ao salvar.
- **NF-e:** XML sem DTD nem entidades externas, limite de tamanho, tipo conferido pelo conteúdo; arquivo original em armazenamento de objetos atrás de uma interface; chave de acesso única por organização.
- **Conta a pagar:** Compras publica o evento (recebida, estornada); o financeiro consome quando existir.
- **Permissões** do catálogo `02d` (estoque, insumo, fornecedor, compra), com a grafia que o código já usa; ajuste e consumo interno têm limite decidido no handler com valores do servidor.
- **Telas** em `/gestao` (estoque, insumo, inventário, compras, fornecedores, ficha no produto), seguindo o protótipo nos dois modos; contagem e perda também no celular. Contrato OpenAPI regenerado.
- **ADRs a escrever:** estoque e custo; NF-e e armazenamento de arquivos.
- **Ordem** *(proposta)*: insumos; movimentos e saldo; ficha e reserva; compras; alertas; inventário e perdas; disponibilidade; NF-e; transferência; planilha.

## Testing Decisions
- Bom teste observa o que a rota devolve, o saldo e o extrato resultantes e o aviso entregue; não testa SQL nem classe interna.
- **Seam principal (aprovado pelo dono em 2026-12-08):** HTTP com PostgreSQL real e duas organizações. Cobre permitido, negado e outra organização de cada rota, o lançamento reservando estoque, concorrência na reserva, idempotência, estornos, NF-e real de ponta a ponta e o alerta em até 5 s. Prior art: testes de duas organizações e de endpoints, outbox e concorrência do limite cumulativo.
- **Propriedades (FsCheck):** saldo igual à soma dos movimentos, saldo após coerente, custo médio após qualquer sequência, estorno desfaz exatamente, conversões de ida e volta. Prior art: propriedades de dinheiro.
- **Playwright:** fluxos de compra com entrada, contagem com aprovação e importação, nas quatro resoluções, com axe.
- Gates do CI valem, incluindo piso de mutação para o domínio de estoque.

## Out of Scope
Lotes e validade; vários locais por unidade (o modelo fica preparado); pedido de compra enviado ao fornecedor e rotina do fornecedor (F3.17); contas a pagar e relatórios de CMV (financeiro); central de notificações, push, e-mail e WhatsApp; consulta à SEFAZ; leitura de nota por foto; operação offline do estoque.

## Further Notes
Critério de saída (R6): saldo sempre igual à soma dos movimentos com verificação automática; concorrência na reserva testada; NF-e real importada de ponta a ponta; alertas em até 5 s. É preciso um XML de NF-e real de um fornecedor do cliente (anonimizado). A Fase 2 ainda espera o piloto em modo sombra e a aprovação do dono.
