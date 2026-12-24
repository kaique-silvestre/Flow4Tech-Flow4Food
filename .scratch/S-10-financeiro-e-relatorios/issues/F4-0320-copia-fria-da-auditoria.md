# F4-0320: Cópia fria mensal e imutável da trilha de auditoria

**What to build:** Job mensal copia a trilha de auditoria de cada organização para a camada fria com o hash da última linha do mês como âncora; a trilha não é apagada; o verificador confere a cópia contra a âncora. História 84.

**Blocked by:** F4-0315

**Touches:** backend/src/Infrastructure/Audit/** (job da cópia), backend/migrations (nova, registro das cópias)

**Nature:** objective

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Cópia de um mês conhecido confere com a âncora; adulteração detectada
- [ ] Nada é apagado do banco
- [ ] Idempotente por organização e mês
