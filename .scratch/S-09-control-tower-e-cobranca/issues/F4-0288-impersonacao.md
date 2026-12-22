# F4-0288: Impersonação com política por administrador

**What to build:** Política por administrador (leitura/escrita, tempo, motivo, organizações), pedido de impersonação na ficha, sessão do app marcada com o administrador real, faixa fixa no app, só leitura recusada no servidor, fim automático, registro de entrada e saída na auditoria da organização, sem acesso a segredo, chave global de desligar. **Decisão 3 da spec aprovada em 2026-12-20** (adotada a recomendação: super admin livre, Suporte só leitura 30 min com motivo nas organizações atribuídas). Histórias 51 a 59.

**Blocked by:** F4-0277, F4-0279; decisão (aprovada: recomendação, 2026-12-20) 3 do dono

**Touches:** backend/src/Plataforma/**, backend/src/Identidade/** (sessão marcada), backend/src/Infrastructure/Audit/** (ator real), backend/src/Api/**, frontend/control/src/features/impersonacao/**, frontend/app/src/shell/**

**Nature:** mixed

**Status:** done

- [x] Ato durante a impersonação grava o administrador real como ator
- [x] Modo leitura recusa toda escrita no servidor; sessão expira no limite
- [x] Pedido fora da política (organização, modo, tempo, motivo) é recusado
- [x] A organização vê entrada e saída na auditoria dela
- [x] Funciona com a organização bloqueada
- [x] Chave global encerra as sessões de impersonação abertas

Decisão do dono (2026-12-21): em organização suspensa ou bloqueada a impersonação vale só em leitura, mesmo pedida em modo escrita.
