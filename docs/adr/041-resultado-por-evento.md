# 041. Resultado por evento: vendas da janela, congeladas por janela

- Status: accepted
- Date: 2026-12-28

## Context
O dono quer saber se o evento valeu (S-12, histórias 33, 34 e 38). Os relatórios leem só as tabelas `relatorio_*` (ADR-025), que guardam o dia operacional de cada item, não a hora do lançamento; um evento das 20:00 às 02:00 não cabe num dia. O mês antigo é arquivado e as comandas saem do banco (ADR-036). No calendário, o evento muda de hora, é dividido, movido e excluído.

## Decision
- **O que conta:** itens lançados (`rodadas.enviada_em`) na janela `[início, fim)` do evento, no fuso da unidade, atravessando a meia-noite, em comandas **fechadas**. Desconto do item sai do item; desconto da comanda é rateado por `RegrasDeDivisao.Distribuir` entre todos os itens dela, também os de fora da janela. Ficam fora: cancelados, cortesias e brindes (como nos relatórios de venda), taxa de serviço e gorjeta. Estorno de pagamento não tem item e não entra.
- **Resultado** = consumo + couvert − custo do que foi vendido (congelado no lançamento) − custos do evento (cada custo pelo real, senão pelo previsto). O couvert é o produto apontado no evento: a linha está em consumo ou em couvert, nunca nos dois.
- **Exceção ao ADR-025:** `Relatorios` lê as comandas por um contrato de leitura de `Comandas` (`ILeituraDeVendasDaJanela`) e os eventos por um de `Calendario` (`EventosParaResultado`, aresta nova `Relatorios -> Calendario`). Nenhum dos dois expõe tabela.
- **Congela a janela, não o evento.** `relatorio_vendas_janela` tem chave (unidade, desde, até) e uma linha por produto em `jsonb`, sem chave estrangeira para comanda nem calendário. Congela na primeira leitura depois do fim com todas as comandas da janela fechadas, e, para quem nunca abriu, no passo 1 do arquivamento do mês. Couvert e custos do evento são aplicados na leitura: informar o cachê real depois muda o resultado sem recalcular.
- **Recalcular** relê as comandas (lançamento que chegou atrasado de um aparelho sem conexão). Só com o mês quente; depois, 409 `mes-arquivado`.
- **Eventos na mesma hora** recebem a venda inteira cada um, com aviso.
- **Fim no dia seguinte** (hora do fim menor que a do início) só para o tipo `evento`; tarefa continua no mesmo dia.

## Consequences
Dividir, mover ou excluir o evento não perde a venda congelada, e dois eventos na mesma hora leem a mesma linha. Mudar a hora do evento muda a janela: com o mês quente, calcula de novo; com o mês arquivado e a janela nunca congelada, a tela diz que não dá mais. Uma comanda ainda aberta quando o mês é arquivado deixa de segurar o resultado. O índice novo `rodadas_por_envio` serve à leitura por hora.

## Alternatives considered
Guardar a hora em `relatorio_itens_vendidos`: exigiria reconstruir o histórico, que é recusado com mês arquivado. Congelar por evento: cada divisão ou mudança de série teria de levar o resultado junto, e `Calendario` não pode chamar `Relatorios`. Dividir a venda entre eventos simultâneos: não há critério que o dono reconheça.
