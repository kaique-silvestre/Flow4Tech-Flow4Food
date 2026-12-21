# F4-0284: Comunicados com segmentação

**What to build:** Publicar comunicado para todas ou organizações escolhidas, com expiração; o app mostra uma vez, a pessoa marca lido; a Control Tower mostra a leitura por usuário. Histórias 48 a 50.

**Blocked by:** F4-0277

**Touches:** backend/src/Plataforma/**, backend/migrations/0380_*, backend/src/Api/**, frontend/control/src/features/comunicados/**, frontend/app/src/shell/**

**Nature:** mixed

**Status:** done

- [x] Organização fora do alvo não recebe o comunicado
- [x] Expirado não aparece
- [x] Lido não volta e a leitura aparece na Control Tower
- [x] Exige `comunicado:publicar`
