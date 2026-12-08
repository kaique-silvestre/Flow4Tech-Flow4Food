# F4-0215: Teto do pool de conexões da aplicação

**Status:** done

Origem: F4-0157, achado 1 (500 com `53300` no P3 com o pool padrão do Npgsql).

- [x] Pool limitado a 40 por instância (`DatabasePool`), ajustável por `Flow4Tech__Banco__PoolMaximo`
- [x] Valor escrito na conexão vence (`?maxpoolsize=N` em `DATABASE_URL`, `Maximum Pool Size` em `ConnectionStrings__Default`)
- [x] Documentado em `docs/agents/project.md`
- [x] Testes: `DatabasePoolTests` (valor puro e data source do host)
- [x] P3 do F4-0157 repetido com o teto 40: 0 falhas (3 execuções)

P3, p95 em ms, mesma sessão (carga média da máquina ~31, não comparável com 2026-11-29):

| Pool | abrir comanda | lançar rodada | falhas |
|---|---|---|---|
| 40 | 2106,6 / 2463,9 | 1241,3 / 1076,5 | 0 |
| 80 | 6599,7 / 6136,4 | 485,9 / 712,0 | 0 |

Premissas: `max_connections` 100 (o do Railway não foi verificado), uma réplica, duas sobrepostas no deploy. O SSE não segura conexão. Acima do teto a requisição espera (timeout de 15 s do Npgsql). As metas de latência sob saturação continuam fora (achado 2 do F4-0157, não é deste ticket).
