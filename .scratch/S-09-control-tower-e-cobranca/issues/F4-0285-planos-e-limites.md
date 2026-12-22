# F4-0285: Planos e limites

**What to build:** Catálogo de planos (preço mensal, limite de usuários e de unidades), vínculo e troca de plano da organização com motivo, recusa de limite abaixo do uso, limites aplicados no servidor do app, coluna por plano na matriz de funcionalidades. **Decisão 1 da spec aprovada em 2026-12-20** (adotada a recomendação: catálogo editável, plano único Piloto sem limite para a casa atual). Histórias 25 a 28.

**Blocked by:** F4-0277; decisão (aprovada: recomendação, 2026-12-20) 1 do dono

**Touches:** backend/src/Plataforma/**, backend/src/Identidade/Application/** e Organizacao (limites), backend/migrations/0390_*, backend/src/Api/**, frontend/control/src/features/planos/**

**Nature:** mixed

**Status:** done

- [x] Usuário ou unidade acima do limite do plano é recusado no app com a razão
- [x] Plano não aceita limite abaixo do uso de alguma organização
- [x] Troca de plano grava motivo e histórico
- [x] Exige `plano:gerenciar`

Nota: a coluna por plano da matriz de funcionalidades ficou com o F4-0283 (que lê o plano por `IPlanoDaOrganizacao`).
