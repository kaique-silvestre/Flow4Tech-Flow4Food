# Carga: dados de volume e cenarios k6 (F4-0252)

Mede o sistema contra RNF1/RNF2 (`.scratch/S-00-novo-sistema/02b-requisitos-nao-funcionais.md`) em containers locais. **Nunca** roda no CI, em staging nem em producao: o gerador recusa qualquer banco que nao seja local (`localhost`, `127.0.0.1`, `::1`, `db`, `host.docker.internal`) com saida 2.

Ferramentas em `backend/tools/Carga/` (gerador, verificador, amostrador da fila, `run.sh`, `resumir.py`, `compose.carga.yml`, `k6/*.js`) e testes em `backend/tools/Carga.Tests/`. Os projetos NAO estao na `Flow4Tech.sln` (nao entram no build/CI padrao): `dotnet test backend/tools/Carga.Tests` roda os testes (precisa de Docker).

## Ambiente isolado
Projeto compose `flow4tech-carga` (nao colide com o `docker compose` da raiz): PostgreSQL 17 em `127.0.0.1:57432` (2 CPU, 2 GB), API em `127.0.0.1:57080` (2 CPU, 1 GB), k6 (imagem fixada por digest, v2.4.0; 2 CPU, 1 GB), gerador (2 CPU, 2 GB). Portas por `CARGA_DB_PORT` e `CARGA_API_PORT`. Segredos sao descartaveis e so existem no compose.

## Dados de volume (determinísticos)
Semente fixa (20260101), gerador versionado (`VersaoDoGerador`), tres organizacoes: casa grande (ate 1.500 comandas/dia, 50 garcons, 8 caixas, 120 mesas, 80 produtos, 400 insumos), media (400/dia) e pequena (120/dia), 12 meses (365 dias) terminando ontem. Curva horaria realista (pico 21h), ticket medio R$ 80 a 180, cancelamento 1% a 5%, divisao de pagamento em 1 a 3 formas, troco, gorjeta, turno por caixa, livro de estoque e base de leitura dos relatorios. O historico entra por INSERT em lote (`unnest`) pelo papel da aplicacao (a RLS recusa `COPY`), com eventos do outbox ja marcados como processados. Desde a versao 2 (F4-0321) o historico inclui o financeiro (`HistoricoFinanceiro.cs`): contas a receber de cada pagamento em cartao com taxa e prazo, repasses baixados, 60 contas a pagar por mes (dois meses futuros em aberto), lancamentos e saldos, e os meses encerrados em `relatorio_mes`.

Perfil `pequeno` (21 dias, ~1.600 comandas) para fumaca; `completo` para a medicao. `gerar` termina rodando 99 verificacoes SQL independentes do gerador (totais, conta = pagamentos, numeracao sem buracos, base de leitura = operacional por dia, livro de estoque e saldos, outbox sem pendentes). Rodar de novo e idempotente (dias ja escritos sao pulados). `verificar ... --reconstruir` chama o `POST /relatorios/reconstruir` real e compara o hash das 5 tabelas da base de leitura antes e depois.

## Comandos (da raiz do repositorio)
```
backend/tools/Carga/run.sh subir                         # db, migracoes, api
backend/tools/Carga/run.sh gerar completo                # dados de volume + verificacoes
backend/tools/Carga/run.sh cenario pico                  # um cenario (adicione --smoke para o roteiro curto)
backend/tools/Carga/run.sh cenario fechamento|relatorio|importacao
backend/tools/Carga/run.sh descer --volumes              # para tudo e apaga o volume
```
Cenarios: `pico` (3 casas; 3 fases por casa: realista, pico, estresse), `fechamento` (casa grande: caixas fecham comandas abertas em paralelo e o turno, com garcons nas outras casas), `relatorio` (20 garcons no pico + dono da casa grande e da media lendo relatorios do dia e de 12 meses), `importacao` (planilha de 1.990 linhas, previa e aplicar, 3 vezes, com garcons). Cada execucao grava em `backend/tools/Carga/out/<cenario>-<carimbo>[-smoke]/`: `ambiente.txt` (commit, maquina, limites, carga no inicio), `*.json`/`*.log` do k6, `fila.jsonl` (fila do outbox por casa a cada 5 s, antes/durante/depois), `recursos.jsonl` (`docker stats`), e `resumo.md` (modelo do relatorio, gerado por `resumir.py`). `out/` nao e versionado: o relatorio oficial e copiado para `docs/runbooks/carga-relatorio-AAAA-MM-DD.md`.

## Metas e limiares (RNF2, p95)
Lancar item < 300 ms; abrir comanda e pagar < 500 ms; relatorio do dia < 3 s; relatorio longo (12 meses) < 10 s; erros ~0 (`http_req_failed` < 0,1%). **Hipoteses registradas** (RNF2 nao tem numero): fechar comanda e fechar caixa 500 ms; ler a conta 1,5 s; importacao 10 s (provisoria). A fase `estresse` do `pico` so informa (sem meta). Login: cada VU usa uma sessao propria obtida no `setup()` com login real, um por vez com pausa (Argon2id gasta memoria); a protecao de login nao e alterada.

## Cozinha (F4-0334)
`backend/tools/Carga/run.sh cozinha [minutos]`, depois de `gerar`. Toca 3 horas de servico (900 itens, 40% bar) na casa grande, nesse numero de minutos (padrao 15; menos minutos = mesmo volume, mais rapido). Garcons lancam em ritmo constante; um cozinheiro por praca le a fila quando o fluxo avisa e move os pedidos; cada impressora tem duas estacoes que caem a cada 2 a 7 s; a cada 5 s, dez eventos ja entregues voltam ao outbox sem o recibo da cozinha.

Metas: rodada ate a tela da praca p95 < 2 s; lancamento do garcom p95 < 300 ms. No fim confere no banco que nada se perdeu, duplicou ou imprimiu duas vezes; grava `cozinha.md` em `out/` e sai com 1 se algo falhar. Liga a fila de preparo e a impressao automatica da casa e deixa comandas abertas.

## Medicao oficial (maquina livre)
1. Feche tudo o que consome CPU, tampa aberta, na tomada; rode sob `caffeinate -i -s`. Registre a maquina e a carga (o `ambiente.txt` ja traz `uptime`).
2. `caffeinate -i -s backend/tools/Carga/run.sh subir && caffeinate -i -s backend/tools/Carga/run.sh gerar completo`
3. Para cada cenario, nesta ordem, com `caffeinate -i -s backend/tools/Carga/run.sh cenario <nome>`; apos cada um, restaure o banco (o cenario deixa comandas vivas): `pg_dump -Fc` logo apos o `gerar` e `pg_restore --clean` antes de cada cenario.
4. Duracao esperada: geracao ~25 a 30 min (estimativa pela fumaca; nao medida no volume completo); cada cenario: `pico` ~11 min (3 x 180 s + login + escoamento), `fechamento` ~5 a 10 min, `relatorio` ~12 min, `importacao` ~4 min. Total ~1,5 h com restauracoes. Disco: estimativa 3 a 5 GB no volume do banco (a fumaca de 21 dias deu ~31 MB; o completo tem ~17x os dias e ~14x o volume por dia na casa grande), mais o dump. A medir.
5. Copie cada `resumo.md` para o relatorio versionado, preencha o veredito; meta nao atingida vira ticket com a causa.

## O que a fumaca provou e o que ainda nao foi medido
Fumaca (perfil `pequeno`): os quatro cenarios rodam de ponta a ponta e geram relatorio; numeros de fumaca NAO valem como medicao. Volume completo com o cenario `relatorio` medido em 2026-12-26 na nuvem (`carga-relatorio-2026-12-26.md`: geracao em 499 s, banco de 5,1 GB). Cenario `pico` no volume completo medido em 2026-12-28 (`carga-relatorio-2026-12-28.md`). Nao medidos: `fechamento` e `importacao` no volume completo; o tempo do `reconstruir` no volume completo (extrapolado de ~6 ms/evento: ~1,5 M eventos, ~2,5 h, bloqueando os consumidores da organizacao); auditoria, cortesias, perdas, estornos e aprovacoes no historico; a fila de comissoes do historico.

## Achados da fumaca
- Deadlock (PostgreSQL 40P01) com garcons simultaneos na mesma casa: `INSERT INTO outbox_eventos` (gatilho que grava `outbox_organizacoes_pendentes`) contra `SELECT pg_advisory_xact_lock(...)` da trilha de auditoria (`PostgresAuditLog`), ordens de lock invertidas entre dois pedidos da mesma organizacao. Resultado: 500 em `POST /comandas` e `POST /comandas/{id}/rodadas` (11 deadlocks numa fumaca de 25 s com 8 garcons). Evidencia: log do banco do compose (`docker logs flow4tech-carga-db-1`) e `api_erros_no_log` no `ambiente.txt`. **Corrigido no F4-0265** (migracao `0300`: o gatilho de registro passou a disparar no COMMIT, a ultima trava; ordem das travas no ADR-003). Fumaca `pico` depois da correcao (perfil `pequeno`, maquina com load average ~60): 0 deadlocks no log do banco, taxa de falha HTTP 0 nas tres casas, `api_erros_no_log: 0`; as metas de latencia da fumaca nao foram todas atingidas (maquina compartilhada), o que nao vale como medicao. Segue valendo refazer na medicao oficial.
