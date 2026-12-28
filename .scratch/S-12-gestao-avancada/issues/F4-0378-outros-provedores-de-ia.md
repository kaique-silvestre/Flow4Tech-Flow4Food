# F4-0378: OpenAI e Google como provedores

**What to build:** O dono pode escolher também OpenAI ou Google, com o mesmo teste de chave, lista de modelos, conversa e consultas. Histórias 78.

**Blocked by:** F4-0373

**Touches:** backend/src/Assistente/** (adaptadores), frontend/app/src/features/assistente/**

**Nature:** objective

**tdd-scope:** required

**Migrações reservadas:** 1050..1059

**Status:** done

- [x] A mesma suíte de contrato passa nos três adaptadores: resposta aos poucos, consulta, erro, lentidão, queda e consumo
- [x] Escritos com a documentação atual de cada provedor aberta
- [x] Trocar de provedor no meio não quebra conversas antigas

Consumo: OpenAI e Google cobertos em `ProvedoresDeIaTests`; o da Anthropic é preenchido pelo F4-0375. Quando os dois estiverem juntos, acrescente `anthropic` ao teste `The_spending_counts_the_cache_and_the_thinking_also_when_it_is_cut`. Nenhum adaptador foi testado com uma chave real. Sem migração (1050..1059 livre).
