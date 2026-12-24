# F4-0318: Rotina de arquivamento mensal com leitura conferida antes de apagar

**What to build:** Job por organização e mês, fora do pico, em lotes: garante agregados mensais, exporta (comandas e filhos, movimentos de estoque, outbox consumido, notificações, lembretes entregues), lê de volta e confere contagem e hash, grava `arquivamentos`, apaga em lotes filhos antes dos pais sob RLS, audita. Falha antes de apagar para tudo. Meses arquivados ficam com agregados congelados; a reconstrução recusa apagá-los. Sem provedor configurado: modo exportar e conferir sem apagar. Histórias 77, 78, 80 e 85. ADR do ciclo de vida.

**Blocked by:** F4-0307, F4-0315, F4-0317

**Touches:** backend/src/Infrastructure/** (rotina de arquivamento), backend/src/Relatorios/** (meses congelados, reconstrução recusa), backend/migrations (nova: `arquivamentos`), módulos das tabelas arquivadas (contratos de exportação por tabela), docs/adr (ciclo de vida, sem particionar, gatilho)

**Nature:** objective

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Arquivar um mês conhecido: linhas saem só daquela organização e mês; relatórios do mês respondem igual pelos agregados
- [ ] Arquivo adulterado ou leitura divergente: nada é apagado
- [ ] Venda nova concorrente não é apagada
- [ ] Reconstrução recusa mês arquivado
- [ ] Primeiro arquivamento real em produção só com `pg_dump` manual e OK do dono
