# F4-0292: Aceitar convite aplica o perfil e a unidade escolhidos

**What to build:** Quem convida escolhe perfil e unidade inicial; o convite guarda os dois e o aceite publica `ConviteAceito` com eles, mas nenhum consumidor existe: a pessoa entra sem perfil e sem unidade. O aceite passa a atribuir o perfil e a unidade do convite (consumidor idempotente do evento ou na mesma unidade de trabalho), com auditoria. Perfil ou unidade removidos depois do convite: a pessoa entra sem eles, sem erro. Aprovado pelo dono em 2026-12-22, antes do piloto.

**Blocked by:** None

**Touches:** backend/src/Identidade/**, backend/src/Permissoes/**, backend/src/Organizacao/**, backend/tests/**

**Nature:** objective

**tdd-scope:** required (seam: aceite pela rota autenticada contra PostgreSQL real)

**Status:** ready-for-agent

- [ ] Aceite com perfil e unidade: a pessoa entra com os dois
- [ ] Aceite sem perfil ou unidade, ou com eles removidos: entra sem eles, sem erro
- [ ] Atribuição auditada; reentrega do evento não duplica
- [ ] Outra organização não é afetada
