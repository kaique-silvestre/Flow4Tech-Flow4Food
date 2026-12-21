# F4-0276: Auditoria da plataforma

**What to build:** Tela de auditoria da plataforma: tabela paginada (25), busca, filtro por pessoa, tipo e período, hash encadeado por linha e "Verificar integridade" que refaz a cadeia e aponta o primeiro registro adulterado. Histórias 12 a 14.

**Blocked by:** F4-0275

**Touches:** backend/src/Plataforma/** (consulta e verificação), backend/src/Api/**, frontend/control/src/features/auditoria/**

**Nature:** mixed

**Status:** done

- [x] Lista filtra por pessoa, tipo e período, paginada
- [x] Verificação acusa registro adulterado no banco e passa com a cadeia íntegra
- [x] Exige `auditoria_plataforma:ver`; sem ela, 403 e tela de permissão
