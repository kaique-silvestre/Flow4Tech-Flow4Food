# F4-0238: Conferência com o legado e fechamento da fase

**What to build:** Comando de verificação que compara os totais de cada relatório com a exportação do sistema antigo para o mesmo período, lista as diferenças com a causa e fecha a fase com a aprovação do dono. Histórias 76 e 77.

**Blocked by:** F4-0223, F4-0224, F4-0225, F4-0226, F4-0227, F4-0228, F4-0229, F4-0230, F4-0231, F4-0232, F4-0233, F4-0234, F4-0235, F4-0236, F4-0237

**Touches:** backend/tools/**, docs/**

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Status:** blocked (espera a exportação do tenant 4; o dono adiou em 2026-12-19)

- [ ] Diferença aceita é zero; cada diferença vira uma linha com causa
- [ ] Depende da exportação do tenant 4 entregue pelo dono; sem ela o ticket para em `blocked`
- [ ] Aprovação do dono registrada
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
