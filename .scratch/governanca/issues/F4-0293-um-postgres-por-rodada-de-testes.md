# F4-0293: Um PostgreSQL por rodada de testes, um banco por classe

**What to build:** Hoje cada classe de teste de integração sobe o próprio contêiner PostgreSQL (cerca de 20 em `Flow4Tech.Tests`, mais os de Isolation, Audit, Outbox, Authorization, Organizacao, Identidade) e o xUnit roda várias em paralelo: a máquina do dono chegou a 85% de CPU. Passar para UM contêiner por processo de teste, migrações aplicadas uma vez num banco modelo e cada classe com o seu banco clonado (`CREATE DATABASE ... TEMPLATE`), mantendo o isolamento entre classes. O contêiner de teste roda com `fsync=off`, `synchronous_commit=off` e `full_page_writes=off`. Pedido do dono em 2026-12-22.

**Blocked by:** None

**Touches:** backend/tests/** (fixtures, `PostgresDeTeste`), docs/agents/ci-gates.md, CLAUDE.md (só se a linha de testes mudar)

**Nature:** objective

**tdd-scope:** none (infra de teste; prova = suíte verde e contagem de contêineres)

**Status:** ready-for-agent

- [ ] Um contêiner PostgreSQL por processo de teste (assembly), reaproveitado por todas as classes
- [ ] Cada classe recebe banco próprio clonado do modelo migrado; nenhum teste vê dado de outra classe
- [ ] Papéis (`flow4tech_owner`, `flow4tech_app`) e RLS continuam iguais aos de produção; testes de migração/deploy que precisam de banco vazio continuam com banco vazio
- [ ] Contêiner de teste com `fsync=off`, `synchronous_commit=off`, `full_page_writes=off`
- [ ] Suíte completa verde; tempo e número de contêineres antes/depois registrados
