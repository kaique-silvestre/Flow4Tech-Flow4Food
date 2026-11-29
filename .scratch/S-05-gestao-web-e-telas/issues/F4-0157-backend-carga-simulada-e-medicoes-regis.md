# F4-0157: G10 backend: carga simulada e medicoes registradas para a Fase 2

**What to build:** block G of slice S-05 (see the spec, Solução e Decisões de implementação). Ticket de backend: backend primeiro, sem tela.
**Blocked by: F4-0156**
**Touches:** backend/src/**, backend/migrations/**, backend/tests/**
**Nature:** backend
**tdd-scope:** required
**Status:** in-review (medições registradas; decisões do dono pendentes, ver abaixo)

- [ ] Critérios: ver o item correspondente da spec (critérios 11 a 14 e 1 a 10 conforme o G). Para o G10: critério 13, medições registradas abaixo; a aprovação do cliente sobre o fluxo NÃO está coberta (F4-0158, dono).
- [ ] Toda rota nova declara RequireSession e RequirePermission, audita na mesma unidade de trabalho e tem teste de caso permitido, negado e de outra organização. Não se aplica: este ticket não cria nem altera rota.

## Medições (2026-11-29)

Só banco local descartável. Nada foi medido em staging, produção ou serviço externo.

### Máquina
- Apple M1 Max, 10 CPUs (8 de desempenho, 2 de eficiência), 32 GB; macOS 27.2.1.
- Docker Desktop (engine 29.9.3), VM com 10 CPUs e 7,7 GiB; PostgreSQL 17.11 (`postgres:17-alpine` via Testcontainers, configuração padrão, `max_connections` 100).
- .NET 10.0.15 (SDK 10.0.404), build Release, coletor de lixo de servidor (como no `runtimeconfig` da API).
- API, gerador de carga e banco na MESMA máquina, que NÃO estava ociosa (processos de outro projeto em paralelo): a carga média de cada execução está nas tabelas (entre 2,90 e 27,07 para 10 CPUs). Os registros de energia mostram a máquina na bateria.

### Método
- Arnês: `backend/tests/Flow4Tech.Tests/CargaSimulada.cs`. A API real sobe como processo (Kestrel em loopback, só variáveis de ambiente, credencial `flow4tech_app` com RLS), banco novo e migrado a cada execução. Não usa k6 (o plano T7 cita k6; evitou-se dependência nova).
- Duas organizações ao mesmo tempo, uma unidade cada. Garçom: abre comanda, lança 3 rodadas (1 a 3 produtos, quantidade 1 a 3) e lê os itens. Caixa: lê a conta, recebe em dinheiro, fecha a comanda e lê o turno. No fim, todos os caixas fecham o turno no mesmo instante.
- Cada pessoa e o gerente (central) mantêm uma tela ao vivo como o front: um fluxo SSE (`/comandas/fluxo`, intervalo padrão de 1 s) e recarga da lista (ou da central) quando a versão avança; fluxo caído reabre após 1 s. Pior caso assumido: todas as telas ficam na lista.
- Latência no cliente, do envio à leitura do corpo, só de respostas com o status esperado (falhas contadas à parte); percentis por posto mais próximo, sem interpolação. Aquecimento (1 comanda por garçom) fora das amostras.
- "Ouvida na central": do envio da escrita até o primeiro evento com aquela versão no fluxo do gerente. "Central recarregada": até terminar a recarga iniciada depois desse evento. Não inclui desenho no navegador.
- Metas: RNF2 (`02b`, marcadas como propostas) e, para a central, o critério de aceite 6 (3 s).
- Pausa: média entre duas ações de uma pessoa (sorteada entre 50% e 150%); zero satura o servidor.
- Reproduzir (Docker ligado; no macOS use `caffeinate -i` e não feche a tampa):
  `CARGA=1 CARGA_OUT=/tmp/carga.md dotnet test backend/tests/Flow4Tech.Tests/Flow4Tech.Tests.csproj -c Release --filter "FullyQualifiedName~CargaSimuladaIntegrationTests.Medicao"`
  - P1: `CARGA_GARCONS=20 CARGA_CAIXAS=8 CARGA_COMANDAS=300 CARGA_GARCONS_B=5 CARGA_CAIXAS_B=3 CARGA_COMANDAS_B=75 CARGA_PAUSA_MS=2000`
  - P2: sem variáveis (padrão).
  - P3: `CARGA_GARCONS=50 CARGA_CAIXAS=8 CARGA_COMANDAS=600 CARGA_GARCONS_B=10 CARGA_CAIXAS_B=2 CARGA_COMANDAS_B=100` (e a variante com `CARGA_POOL=80`).
  - P4: `CARGA_GARCONS=4 CARGA_CAIXAS=30 CARGA_COMANDAS=300 CARGA_GARCONS_B=2 CARGA_CAIXAS_B=10 CARGA_COMANDAS_B=40 CARGA_PAUSA_MS=200`

### Resultado contra o critério de T7 (p95 na meta, sem erro, sem crescimento de fila)

| Perfil | p95 nas metas | Erros | Central em até 3 s | Fila (outbox) |
|---|---|---|---|---|
| P1 ritmado | sim, 2 de 2 | nenhum | sim (máx 1179,1 e 1140,9 ms) | cresce |
| P2 dia cheio sem pausa | NÃO: abrir comanda 826,7 e 930,7 ms (meta 500); lançar 257,4 (dentro) e 362,2 ms (fora, meta 300) | nenhum | 1 e 9 de 10200 acima de 3 s | cresce |
| P3 concorrência, pool padrão | NÃO: abrir 4820,9 e 4702,5 ms; lançar 350,7 e 455,0 ms | 38 e 34 falhas (HTTP 500 e fluxos cortados) | 146 e 129 acima de 3 s | cresce |
| P3 concorrência, pool 80 | NÃO: abrir 5003,3 e 4981,8 ms; lançar 351,2 e 301,2 ms | nenhum | 126 e 131 acima de 3 s (máx 16295,7 ms) | cresce |
| P4 40 turnos fechados juntos | sim, 2 de 2 | nenhum | sim | cresce |

Em todas as execuções da tabela: nenhuma tela viu comanda de outra organização, nenhuma mudança deixou de chegar à central da própria casa e todos os turnos fecharam sem diferença. Fechamento simultâneo de 40 turnos: p95 180,5 e 159,6 ms, máximo 186,1 e 164,7 ms (sem meta escrita).

### Achados que pedem decisão do dono
1. **Conexões do banco esgotam sob concorrência (erro real).** No P3 com o pool padrão, a API respondeu 500 e cortou fluxos; o log traz `53300: remaining connection slots are reserved for roles with the SUPERUSER attribute`. Causa: o pool padrão do Npgsql (100) é maior que as vagas do papel da aplicação com `max_connections` 100. Repetido 2 de 2. Com `Maximum Pool Size=80`, 0 falhas em 2 de 2. Opções: fixar o teto no código (`AddTenantData`) ou usar `ConnectionStrings__Default` com o parâmetro (`DATABASE_URL` só aceita `sslmode`). O `max_connections` do Railway não foi verificado; com mais de uma instância da API o teto precisaria ser dividido (inferência, não medido).
2. **Abrir comanda e lançar rodada passam da meta quando saturado.** As leituras seguem rápidas. Hipótese NÃO perfilada: serialização no contador de numeração por unidade/dia e na trava da cadeia de auditoria por organização (risco já escrito na spec S-03). No ritmo de P1 (375 comandas em cerca de 245 s) as metas sobram. Decidir se isso basta para a Fase 2 ou se abre ticket de perfil.
3. **Outbox não é consumido.** O host não registra `OutboxDispatcher` nem `OutboxSweeper`: ao fim de toda execução, pendentes = eventos gravados. A condição "sem crescimento de fila" do T7 não é atendida e o pré-requisito P3 citado na spec S-05 (despachante ligado em produção) não está no código. O fluxo ao vivo não depende dele (lê o outbox direto).
4. **Central acima de 3 s na cauda quando saturado** (P2 e P3): o critério 6 vale no ritmo medido em P1 e P4, não sob saturação.

### Não medido
- Rede real, Railway, TLS, proxy e 4G (a meta de tela em 4G abaixo de 1,5 s não foi medida: só o tempo do servidor da lista e do caixa); desenho no navegador; celular de entrada.
- Relatório longo durante o pico (não há relatório nesta fase) e importação grande em worker (não há worker; a importação do cardápio não entrou na carga).
- Volume histórico (S2: 12 meses), metas de escala do RNF1 (1.000 organizações, 5.000 usuários), várias unidades por organização, várias instâncias da API, execução longa (a maior durou cerca de 4 min).
- Rotas fora do roteiro: estorno, clientes, fiado, voucher, promoções, reservas, agenda, perfis, descontos, divisão, transferência, mesas, opções de produto, pagamento que não seja dinheiro.
- Metas de toques e de tempo em uso real e a aprovação do cliente (critério de saída da Fase 2).

### Execuções descartadas
- Uma rodada preliminar com versão anterior do arnês (fluxo caído não reabria) foi substituída; o `53300` já tinha aparecido nela.
- Uma execução de P4 e uma de P1 rodaram com o notebook suspenso (tampa fechada, `pmset -g log`): os tokens venceram e houve 401 em massa. Foram refeitas e não estão nas tabelas.

### Números

#### P1 ritmado

Perfil: casa A 20 garçons, 8 caixas, 300 comandas; casa B 5 garçons, 3 caixas, 75 comandas; 3 rodadas por comanda; pausa média 2000 ms; 38 telas ao vivo.

| Execução | Início UTC | Duração s | Requisições | req/s | Carga da máquina antes (1/5/15 min) | Depois | CPU da API s | Pico RSS MB |
|---|---|---|---|---|---|---|---|---|
| exec. 1 | 2026-11-29 04:38:17 | 246.2 | 9506 | 38.6 | 9.86 8.68 10.48 | 4.51 7.10 9.38 | 126.7 | 696 |
| exec. 2 | 2026-11-29 11:52:03 | 244.5 | 9530 | 39.0 | 5.10 15.14 15.06 | 2.90 8.28 12.00 | 115.8 | 705 |

Latência em ms, p50 / p95 / p99 / máx (n); `FORA` = p95 acima da meta.

| Operação (meta p95) | exec. 1 | exec. 2 |
|---|---|---|
| abrir comanda (500) | 33.6 / 63.7 / 84.7 / 91.8 (375) | 28.4 / 52.7 / 71.7 / 81.2 (375) |
| lançar rodada (item) (300) | 42.9 / 83.0 / 97.4 / 122.8 (1125) | 34.8 / 66.2 / 81.2 / 94.8 (1125) |
| ler itens da comanda (sem meta) | 20.4 / 40.1 / 50.0 / 63.5 (1125) | 15.8 / 30.7 / 41.6 / 55.2 (1125) |
| ler a conta (sem meta) | 28.3 / 55.1 / 66.5 / 73.3 (375) | 20.4 / 43.7 / 54.9 / 75.6 (375) |
| registrar pagamento (500) | 52.0 / 83.4 / 106.2 / 119.7 (375) | 36.9 / 68.5 / 83.8 / 92.2 (375) |
| fechar comanda (sem meta) | 40.3 / 72.7 / 83.3 / 121.4 (375) | 29.0 / 55.1 / 62.3 / 78.3 (375) |
| ler turno atual (caixa) (1500) | 13.3 / 27.5 / 31.5 / 41.8 (375) | 10.1 / 21.0 / 25.6 / 35.6 (375) |
| lista de comandas (recarga ao vivo) (1500) | 30.8 / 44.8 / 59.2 / 77.7 (4913) | 28.4 / 40.3 / 56.3 / 73.5 (4925) |
| central de comandas (recarga ao vivo) (1500) | 32.5 / 47.2 / 57.8 / 70.1 (478) | 28.9 / 41.1 / 56.3 / 77.8 (490) |
| fechar turno (todos ao mesmo tempo) (sem meta) | 77.9 / 91.8 / 91.8 / 91.8 (11) | 66.1 / 81.2 / 81.2 / 81.2 (11) |
| mudança ouvida na central (envio até o evento) (3000) | 575.7 / 1037.6 / 1090.9 / 1145.3 (2250) | 563.1 / 1032.8 / 1078.1 / 1106.3 (2250) |
| mudança na central (envio até a central recarregada) (3000) | 609.9 / 1073.2 / 1126.4 / 1179.1 (2250) | 599.2 / 1063.0 / 1112.0 / 1140.9 (2250) |

| Execução | Mudanças gravadas | Não ouvidas | Mais de 3 s na central | Comandas de outra organização | Turnos sem diferença | Outbox gravados / pendentes | Falhas | Linhas de erro no log |
|---|---|---|---|---|---|---|---|---|
| exec. 1 | 2250 | 0 | 0 | 0 | 11 de 11 | 2464 / 2464 | 0 | 0 |
| exec. 2 | 2250 | 0 | 0 | 0 | 11 de 11 | 2464 / 2464 | 0 | 0 |


#### P2 dia cheio (sem pausa)

Perfil: casa A 20 garçons, 4 caixas, 1500 comandas; casa B 5 garçons, 2 caixas, 200 comandas; 3 rodadas por comanda; pausa média 0 ms; 33 telas ao vivo.

| Execução | Início UTC | Duração s | Requisições | req/s | Carga da máquina antes (1/5/15 min) | Depois | CPU da API s | Pico RSS MB |
|---|---|---|---|---|---|---|---|---|
| exec. 1 | 2026-11-29 04:42:35 | 57.7 | 20649 | 358.0 | 4.51 7.10 9.38 | 18.29 10.69 10.55 | 160.2 | 671 |
| exec. 2 | 2026-11-29 11:46:53 | 64.2 | 20879 | 325.1 | 24.69 22.30 16.02 | 27.07 23.44 16.97 | 167.3 | 674 |

Latência em ms, p50 / p95 / p99 / máx (n); `FORA` = p95 acima da meta.

| Operação (meta p95) | exec. 1 | exec. 2 |
|---|---|---|
| abrir comanda (500) | 187.3 / 826.7 / 1339.1 / 2008.3 (1700) FORA | 185.3 / 930.7 / 1518.9 / 2526.1 (1700) FORA |
| lançar rodada (item) (300) | 76.5 / 257.4 / 685.4 / 2253.5 (5100) | 84.9 / 362.2 / 950.0 / 3713.0 (5100) FORA |
| ler itens da comanda (sem meta) | 15.1 / 31.3 / 52.7 / 79.7 (5100) | 16.1 / 40.7 / 69.3 / 109.7 (5100) |
| ler a conta (sem meta) | 20.2 / 41.0 / 65.5 / 105.4 (1700) | 21.5 / 54.7 / 90.5 / 155.2 (1700) |
| registrar pagamento (500) | 58.8 / 111.1 / 153.9 / 230.0 (1700) | 62.3 / 148.3 / 218.8 / 318.7 (1700) |
| fechar comanda (sem meta) | 49.0 / 94.3 / 141.9 / 222.9 (1700) | 52.6 / 121.6 / 185.7 / 294.6 (1700) |
| ler turno atual (caixa) (1500) | 13.0 / 26.7 / 42.7 / 86.2 (1700) | 13.8 / 36.8 / 64.3 / 110.9 (1700) |
| lista de comandas (recarga ao vivo) (1500) | 26.0 / 93.4 / 103.3 / 112.2 (1860) | 27.7 / 115.5 / 138.9 / 164.0 (2057) |
| central de comandas (recarga ao vivo) (1500) | 30.5 / 94.0 / 99.8 / 106.7 (125) | 38.3 / 124.5 / 139.1 / 144.4 (139) |
| fechar turno (todos ao mesmo tempo) (sem meta) | 51.5 / 56.6 / 56.6 / 56.6 (6) | 50.4 / 56.3 / 56.3 / 56.3 (6) |
| mudança ouvida na central (envio até o evento) (3000) | 631.5 / 1139.7 / 1552.9 / 3012.2 (10200) | 631.5 / 1179.8 / 1703.1 / 4152.0 (10200) |
| mudança na central (envio até a central recarregada) (3000) | 684.3 / 1201.1 / 1609.1 / 3091.0 (10200) | 694.4 / 1264.8 / 1786.4 / 4232.0 (10200) |

| Execução | Mudanças gravadas | Não ouvidas | Mais de 3 s na central | Comandas de outra organização | Turnos sem diferença | Outbox gravados / pendentes | Falhas | Linhas de erro no log |
|---|---|---|---|---|---|---|---|---|
| exec. 1 | 10200 | 0 | 1 | 0 | 6 de 6 | 10404 / 10404 | 0 | 0 |
| exec. 2 | 10200 | 0 | 9 | 0 | 6 de 6 | 10404 / 10404 | 0 | 0 |


#### P3 concorrência (sem pausa)

Perfil: casa A 50 garçons, 8 caixas, 600 comandas; casa B 10 garçons, 2 caixas, 100 comandas; 3 rodadas por comanda; pausa média 0 ms; 72 telas ao vivo.

| Execução | Início UTC | Duração s | Requisições | req/s | Carga da máquina antes (1/5/15 min) | Depois | CPU da API s | Pico RSS MB |
|---|---|---|---|---|---|---|---|---|
| pool padrão 1 | 2026-11-29 04:43:46 | 26.4 | 8990 | 340.8 | 18.29 10.69 10.55 | 20.84 12.17 11.09 | 79.3 | 784 |
| pool padrão 2 | 2026-11-29 11:48:11 | 26.0 | 9068 | 349.0 | 27.07 23.44 16.97 | 25.71 23.41 17.24 | 85.5 | 770 |
| pool 80, 1 | 2026-11-29 04:44:26 | 25.9 | 9117 | 351.8 | 20.84 12.17 11.09 | 24.20 13.91 11.76 | 82.2 | 773 |
| pool 80, 2 | 2026-11-29 11:48:51 | 24.9 | 9010 | 361.4 | 25.71 23.41 17.24 | 23.57 23.02 17.38 | 87.8 | 779 |

Latência em ms, p50 / p95 / p99 / máx (n); `FORA` = p95 acima da meta.

| Operação (meta p95) | pool padrão 1 | pool padrão 2 | pool 80, 1 | pool 80, 2 |
|---|---|---|---|---|
| abrir comanda (500) | 845.9 / 4820.9 / 8570.6 / 9663.7 (694) FORA | 752.0 / 4702.5 / 7683.6 / 9580.5 (697) FORA | 823.9 / 5003.3 / 6909.2 / 15391.4 (700) FORA | 735.4 / 4981.8 / 7961.9 / 13715.3 (700) FORA |
| lançar rodada (item) (300) | 100.8 / 350.7 / 779.0 / 1058.5 (2082) FORA | 105.6 / 455.0 / 1101.6 / 2711.5 (2089) FORA | 105.1 / 351.2 / 648.7 / 2020.5 (2100) FORA | 98.1 / 301.2 / 572.6 / 1582.9 (2100) FORA |
| ler itens da comanda (sem meta) | 16.7 / 42.0 / 72.1 / 409.7 (2079) | 16.5 / 39.5 / 136.6 / 525.2 (2084) | 15.9 / 49.4 / 116.4 / 157.9 (2100) | 15.8 / 45.7 / 124.6 / 157.0 (2100) |
| ler a conta (sem meta) | 24.2 / 56.6 / 94.5 / 579.7 (692) | 23.4 / 54.9 / 104.0 / 407.5 (696) | 23.4 / 57.8 / 90.9 / 138.2 (700) | 22.2 / 54.2 / 98.3 / 176.5 (700) |
| registrar pagamento (500) | 69.7 / 151.7 / 321.4 / 662.1 (691) | 68.2 / 148.4 / 245.5 / 590.1 (696) | 69.1 / 166.6 / 228.2 / 313.4 (700) | 66.1 / 147.5 / 213.7 / 317.0 (700) |
| fechar comanda (sem meta) | 59.0 / 138.8 / 520.1 / 726.7 (690) | 60.2 / 136.4 / 241.1 / 599.3 (695) | 59.6 / 156.0 / 208.2 / 293.2 (700) | 57.4 / 143.4 / 213.6 / 285.2 (700) |
| ler turno atual (caixa) (1500) | 14.8 / 34.7 / 77.4 / 350.9 (690) | 14.7 / 33.3 / 53.7 / 341.0 (694) | 14.3 / 42.3 / 113.4 / 167.2 (700) | 13.6 / 38.8 / 109.9 / 177.6 (700) |
| lista de comandas (recarga ao vivo) (1500) | 27.2 / 159.6 / 504.9 / 621.7 (1361) | 28.6 / 322.9 / 450.6 / 508.0 (1393) | 41.2 / 142.4 / 159.0 / 179.6 (1388) | 38.4 / 157.7 / 172.6 / 185.2 (1294) |
| central de comandas (recarga ao vivo) (1500) | 31.1 / 233.2 / 396.2 / 396.2 (59) | 32.6 / 275.3 / 494.4 / 494.4 (62) | 58.0 / 155.9 / 179.7 / 179.7 (59) | 46.7 / 165.7 / 174.8 / 174.8 (57) |
| fechar turno (todos ao mesmo tempo) (sem meta) | 60.9 / 79.1 / 79.1 / 79.1 (10) | 60.4 / 73.1 / 73.1 / 73.1 (10) | 75.0 / 97.3 / 97.3 / 97.3 (10) | 56.1 / 69.5 / 69.5 / 69.5 (10) |
| mudança ouvida na central (envio até o evento) (3000) | 684.4 / 2295.0 / 4989.7 / 10467.9 (4157) | 687.4 / 2218.9 / 4850.1 / 9777.4 (4177) | 633.6 / 2120.5 / 5070.6 / 16260.4 (4200) | 651.3 / 2158.5 / 5250.3 / 14360.6 (4200) |
| mudança na central (envio até a central recarregada) (3000) | 743.5 / 2499.3 / 5017.1 / 10537.1 (4157) | 760.3 / 2288.2 / 4912.7 / 9831.2 (4177) | 707.1 / 2203.4 / 5163.5 / 16295.7 (4200) | 729.0 / 2220.4 / 5334.0 / 14400.5 (4200) |

| Execução | Mudanças gravadas | Não ouvidas | Mais de 3 s na central | Comandas de outra organização | Turnos sem diferença | Outbox gravados / pendentes | Falhas | Linhas de erro no log |
|---|---|---|---|---|---|---|---|---|
| pool padrão 1 | 4157 | 0 | 146 | 0 | 10 de 10 | 4579 / 4579 | 38 | 76 |
| pool padrão 2 | 4177 | 0 | 129 | 0 | 10 de 10 | 4599 / 4599 | 34 | 68 |
| pool 80, 1 | 4200 | 0 | 126 | 0 | 10 de 10 | 4622 / 4622 | 0 | 0 |
| pool 80, 2 | 4200 | 0 | 131 | 0 | 10 de 10 | 4622 / 4622 | 0 | 0 |

Falhas de pool padrão 1: 12x lista de comandas (recarga ao vivo): 500; 11x fluxo ao vivo: HttpIOException The response ended prematurely. (ResponseEnded); 6x abrir comanda: 500; 3x ler itens da comanda: 500; 2x ler a conta: 500; 1x fechar comanda: 500; 1x central de comandas (recarga ao vivo): 500; 1x registrar pagamento: 500; 1x fluxo ao vivo: 500.
Falhas de pool padrão 2: 13x fluxo ao vivo: HttpIOException The response ended prematurely. (ResponseEnded); 10x lista de comandas (recarga ao vivo): 500; 5x ler itens da comanda: 500; 3x abrir comanda: 500; 1x lançar rodada (item): 500; 1x fechar comanda: 500; 1x ler turno atual (caixa): 500.

#### P4 fechamento de turno

Perfil: casa A 4 garçons, 30 caixas, 300 comandas; casa B 2 garçons, 10 caixas, 40 comandas; 3 rodadas por comanda; pausa média 200 ms; 48 telas ao vivo.

| Execução | Início UTC | Duração s | Requisições | req/s | Carga da máquina antes (1/5/15 min) | Depois | CPU da API s | Pico RSS MB |
|---|---|---|---|---|---|---|---|---|
| exec. 1 | 2026-11-29 11:49:54 | 118.0 | 9217 | 78.1 | 15.77 21.24 16.90 | 5.10 15.14 15.06 | 90.1 | 635 |
| exec. 2 | 2026-11-29 11:56:19 | 118.3 | 9053 | 76.5 | 2.90 8.28 12.00 | 3.28 6.46 10.73 | 86.2 | 638 |

Latência em ms, p50 / p95 / p99 / máx (n); `FORA` = p95 acima da meta.

| Operação (meta p95) | exec. 1 | exec. 2 |
|---|---|---|
| abrir comanda (500) | 24.0 / 47.5 / 80.1 / 117.7 (340) | 23.7 / 48.5 / 91.8 / 109.2 (340) |
| lançar rodada (item) (300) | 29.7 / 56.5 / 90.7 / 132.8 (1020) | 30.3 / 58.9 / 83.5 / 149.0 (1020) |
| ler itens da comanda (sem meta) | 11.8 / 25.2 / 43.9 / 75.3 (1020) | 11.4 / 24.0 / 35.8 / 70.0 (1020) |
| ler a conta (sem meta) | 16.1 / 30.0 / 46.9 / 70.7 (340) | 16.7 / 35.2 / 50.6 / 88.5 (340) |
| registrar pagamento (500) | 26.3 / 50.8 / 63.2 / 129.8 (340) | 26.1 / 49.8 / 71.5 / 135.2 (340) |
| fechar comanda (sem meta) | 19.7 / 43.4 / 58.6 / 81.1 (340) | 19.4 / 39.9 / 50.3 / 80.4 (340) |
| ler turno atual (caixa) (1500) | 8.3 / 18.5 / 27.9 / 49.6 (340) | 8.2 / 16.1 / 20.6 / 24.7 (340) |
| lista de comandas (recarga ao vivo) (1500) | 24.7 / 52.9 / 84.4 / 101.0 (5321) | 27.4 / 51.7 / 93.1 / 114.2 (5173) |
| central de comandas (recarga ao vivo) (1500) | 27.6 / 66.6 / 91.7 / 99.4 (190) | 30.6 / 54.8 / 104.3 / 126.4 (180) |
| fechar turno (todos ao mesmo tempo) (sem meta) | 125.5 / 180.5 / 186.1 / 186.1 (40) | 111.8 / 159.6 / 164.7 / 164.7 (40) |
| mudança ouvida na central (envio até o evento) (3000) | 537.9 / 997.5 / 1037.1 / 1062.1 (2040) | 543.6 / 1002.7 / 1045.8 / 1092.8 (2040) |
| mudança na central (envio até a central recarregada) (3000) | 574.5 / 1025.9 / 1079.4 / 1130.0 (2040) | 581.4 / 1038.2 / 1076.4 / 1142.8 (2040) |

| Execução | Mudanças gravadas | Não ouvidas | Mais de 3 s na central | Comandas de outra organização | Turnos sem diferença | Outbox gravados / pendentes | Falhas | Linhas de erro no log |
|---|---|---|---|---|---|---|---|---|
| exec. 1 | 2040 | 0 | 0 | 0 | 40 de 40 | 2198 / 2198 | 0 | 0 |
| exec. 2 | 2040 | 0 | 0 | 0 | 40 de 40 | 2198 / 2198 | 0 | 0 |

## Closeout
files: backend/tests/Flow4Tech.Tests/{CargaSimulada,CargaSimuladaIntegrationTests,MedicaoDeCarga,MedicaoDeCargaRulesTests}.cs, this ticket, docs/tickets.md, .scratch/ANTI-ERRORS.md
tests: MedicaoDeCargaRulesTests 3 pass; CargaSimuladaIntegrationTests smoke 1 pass (measured run skipped without CARGA=1); Architecture 133 pass; Flow4Tech.Tests full 1136 pass 1 skip (an earlier full run had 2 failures in ComandasEndpointsTests, message not captured; both pass alone and in the rerun)
proved: nearest-rank percentiles via unit; small two-organization peak (no error, every change heard, no foreign comanda, shifts balanced) via real call on real PostgreSQL; load numbers above via real calls to the API process
not covered: customer approval (F4-0158); items under "Não medido"; the stream reconnect and pool cap of the harness have no automated test (exercised only by the measured P3 runs)
deviations: C# harness instead of k6; no packet file in S-05, closeout kept here; no product code, route or migration changed (findings reported, not fixed)
lint/typecheck: clean (dotnet build 0 warnings 0 errors; dotnet format --verify-no-changes exit 0)
