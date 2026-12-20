# F4-0248: Isolamento de 100% das rotas pelo contrato

**What to build:** Gerador que lê o OpenAPI e chama cada rota de organização como A com identificador de B. Rota global declara justificativa. Histórias 23 a 25.

**Blocked by:** None (can start immediately)

**Touches:** backend/tests/Flow4Tech.Tests/**, backend/tests/Isolation/**, docs/agents/ci-gates.md

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada ou linha de comando contra PostgreSQL real; regras puras em unitário)

**Status:** ready-for-agent

- [ ] Relatório mostra rotas cobertas e total; abaixo de 100% a suíte falha
- [ ] Rota nova sem caso de isolamento nem justificativa de global falha com mensagem clara
- [ ] Nenhuma resposta de A traz dado de B, inclusive em mensagens de erro
- [ ] Com a RLS de uma tabela desligada em banco descartável, a suíte fica vermelha (teste de sanidade)
- [ ] Vazamento real encontrado é corrigido na causa ou relatado, nunca posto em exceção
