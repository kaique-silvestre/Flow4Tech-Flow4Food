# Carga: relatorios de 12 meses no pico do salao (2026-12-26, F4-0321)

**Veredito:** as metas de relatorio da RNF2 foram cumpridas com folga, com 20 garcons trabalhando ao mesmo tempo. Uma tela fora do roteiro (contas a receber) era pesada demais e foi corrigida no F4-0350.

## Ambiente
Conteiner de nuvem com 4 CPUs e 15 GB, compartilhados por tudo. PostgreSQL 17 (2 CPU, 3 GB), API em Release (2 CPU, 1 GB), k6 (1 CPU por processo), codigo do `dev-v2` em 87da4559. Difere do roteiro oficial (`carga.md`): banco com 3 GB em vez de 2, fases de 80 s e 60 s em vez de 180 s, pausa do dono de 1 s em vez de 2 s, e k6 iniciado a mao, nao pelo `run.sh`. Nao e o hardware de producao.

## Dados
Perfil `completo`, 12 meses ate 2026-12-25, gerado em 499 s, 99 de 99 verificacoes certas. Casa grande 361.114 comandas, media 96.399, pequena 28.873; 296.433 contas a receber; 2,1 milhoes de eventos; banco de 5,1 GB.

## Resultado (p95, em ms)
| Operacao | Meta | Rodada 1 (API recem-iniciada) | Rodada 2 (API aquecida) |
|---|---|---|---|
| Relatorio do dia, casa grande | 3000 | 732 | 667 |
| Relatorio de 12 meses, casa grande | 10000 | 1937 | 2088 |
| Relatorio do dia, casa media | 3000 | 327 | 294 |
| Relatorio de 12 meses, casa media | 10000 | 739 | 743 |
| Lancar item, ritmo realista | 300 | 145 | 110 |
| Lancar item, pico | 300 | 154 | 142 |
| Abrir comanda, ritmo realista | 500 | **575** | 219 |
| Abrir comanda, pico | 500 | 64 | 84 |

Nenhum erro HTTP nas duas rodadas. Na rodada 1, abrir comanda passou da meta so na primeira fase: os 20 garcons abrem a primeira comanda no mesmo instante, com a API recem-iniciada. Na rodada 2, com a API aquecida, a meta foi cumprida; 187 respostas foram conflitos esperados (409), que sao mais rapidas e puxam os tempos da rodada 2 um pouco para baixo.

Maior tempo de cada relatorio de 12 meses na rodada 1 (casa grande): vendas por garcom 2837, DRE por competencia 1437, DRE por caixa 1316, fluxo de caixa por mes 1104, CMV por produto 562, engenharia de cardapio 503, vendas por produto 500, pico de vendas 277, fechamento de caixa 73. Do dia: fluxo de caixa 1064, DRE 435, painel 283, vendas 49. O pedido de 12 meses em `POST /relatorios/periodo` responde 202 em 47 ms.

## Achados
- `GET /financeiro/contas-a-receber/todas` devolvia todas as contas da casa: 56 MB em 0,9 s. Corrigido no F4-0350 (500 itens, totais completos).
- `/relatorios/vendas-do-dia` aceita so `dia`; o roteiro passava `de` e `ate`, ignorados. Roteiro corrigido.
