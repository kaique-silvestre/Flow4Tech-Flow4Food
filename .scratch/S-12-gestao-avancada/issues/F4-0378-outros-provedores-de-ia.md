# F4-0378: OpenAI e Google como provedores

**What to build:** O dono pode escolher também OpenAI ou Google, com o mesmo teste de chave, lista de modelos, conversa e consultas. Histórias 78.

**Blocked by:** F4-0373

**Touches:** backend/src/Assistente/** (adaptadores), frontend/app/src/features/assistente/**

**Nature:** objective

**tdd-scope:** required

**Migrações reservadas:** 1050..1059

**Status:** ready-for-agent

- [ ] A mesma suíte de contrato passa nos três adaptadores: resposta aos poucos, consulta, erro, lentidão, queda e consumo
- [ ] Escritos com a documentação atual de cada provedor aberta
- [ ] Trocar de provedor no meio não quebra conversas antigas
