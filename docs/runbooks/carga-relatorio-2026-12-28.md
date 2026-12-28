# Carga: lancamento do garcom com a fase 8 ligada (2026-12-28, F4-0380)

**Veredito:** a meta da RNF2 foi cumprida com folga com os consumidores novos ligados (lucro baixo, preco de compra e orcamento). Lancar item no pico: p95 de 59 ms na casa grande, com meta de 300 ms.

## Ambiente
Conteiner de nuvem com 4 CPUs e 15 GB, compartilhados por tudo. PostgreSQL 17 (2 CPU, 2 GB), API em Release (2 CPU, 1 GB), k6 (1, 0,5 e 0,5 CPU), codigo em 74d4010b (`dev-v2` em c87b92c8 mais o F4-0380). Difere do roteiro oficial (`carga.md`): fases de 80 s e 60 s em vez de 180 s, imagens montadas a mao. Nao e o hardware de producao. Faltavam os tickets F4-0376, F4-0377 e F4-0379 (assistente).

## Dados
Perfil `completo`, 12 meses ate 2026-12-27. Cenario `pico` com 20 garcons na casa grande, 6 na media e 3 na pequena.

Rodada 1: so o salao. Rodada 2: junto, durante 205 s, o dono da casa grande registra uma entrada de estoque mais cara a cada 0,4 s, passando por todos os insumos, e uma conta a pagar a cada quatro entradas, contra um orcamento definido.

## Resultado (p95, em ms)
| Operacao, casa grande | Meta | Rodada 1 | Rodada 2 |
|---|---|---|---|
| Lancar item, ritmo realista | 300 | 49 | 44 |
| Lancar item, pico | 300 | 47 | 59 |
| Lancar item, estresse | so informa | 116 | 145 |
| Abrir comanda, ritmo realista | 500 | 257 | 271 |
| Abrir comanda, pico | 500 | 22 | 30 |

Nenhum erro HTTP nas duas rodadas. Na rodada 2 sairam os avisos de lucro baixo e de orcamento, um de cada tipo, e nenhum evento foi descartado.

## Fila de eventos
No ritmo realista e no pico a fila ficou entre 0 e 37 eventos. No estresse (garcom sem pausa) chegou a 19 mil na rodada 1 e escoou a uns 110 eventos por segundo: os avisos atrasam alguns minutos, o lancamento nao. Cada item lancado publica `estoque.reserva-alterada`, que ja existia antes da fase e e a maior parte da fila.
