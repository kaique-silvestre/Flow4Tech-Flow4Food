# F4-0317: Prazos de retenção por categoria e plano, e aviso prévio de arquivamento

**What to build:** Prazos por categoria nos parâmetros globais da plataforma (decisão 3: quente 24 meses no Piloto, financeiro e vendas 5 anos, notificações 90 dias, log técnico 30 dias), prazo quente sobrescrito pelo plano; aviso ao dono 15 dias antes do mês ser arquivado, com atalho para exportar; exclusão definitiva fica desligada. Telas na Control Tower. Histórias 79 e 82.

**Blocked by:** F4-0305

**Touches:** backend/src/Plataforma/** (parâmetros e plano), backend/src/Api/Control*, backend/migrations (nova), frontend/control/src/** (parâmetros e ficha da organização), backend/src/Notificacoes/** (aviso)

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Prazo efetivo = plano sobre global; mudança auditada na trilha da plataforma
- [ ] Aviso sai uma vez por mês a arquivar, 15 dias antes
- [ ] Exclusão definitiva desligada e sem rota para ligar no app
- [ ] Control: permissão da plataforma, axe
