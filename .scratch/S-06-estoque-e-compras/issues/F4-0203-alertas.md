# F4-0203: Alertas de estoque

**What to build:** Regra geral por unidade e regra por insumo (fixo ou percentual do estoque ideal), aviso no app e silenciar. Histórias 27 a 30.

**Blocked by:** F4-0198

**Touches:** backend/src/Estoque/**, backend/migrations/**, frontend/app/src/features/estoque/**

**Nature:** mixed

**Status:** done

- [x] Aviso chega ao navegador em até 5 s
- [x] Um aviso por queda; só volta após reposição
- [x] Job de reconciliação recupera um aviso perdido; mudança de limite fica no histórico
- [x] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe
