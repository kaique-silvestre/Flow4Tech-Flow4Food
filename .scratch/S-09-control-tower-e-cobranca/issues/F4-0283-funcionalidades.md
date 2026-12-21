# F4-0283: Funcionalidades ligadas por organização e unidade

**What to build:** Matriz funcionalidade × (todas, organização, unidade) com exceção, confirmação com motivo mostrando quantas organizações mudam; o app recebe as ligadas e o servidor recusa a rota desligada. A coluna por plano entra com F4-0285. Histórias 46 e 47.

**Blocked by:** F4-0277

**Touches:** backend/src/Plataforma/**, backend/src/Kernel/** (porta), backend/src/Api/**, frontend/control/src/features/funcionalidades/**, frontend/app/src/shell/**

**Nature:** mixed

**Status:** done

- [x] Funcionalidade desligada some do menu do app e a rota responde recusa no servidor
- [x] Exceção por unidade vence a da organização
- [x] Confirmação mostra o número de organizações afetadas
- [x] Exige `feature_flag:gerenciar`
