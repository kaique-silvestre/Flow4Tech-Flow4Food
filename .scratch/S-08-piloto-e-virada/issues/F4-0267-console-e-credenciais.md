# F4-0267: Ajustes do console de operação e das credenciais

**What to build:** Seis ajustes achados no ensaio do F4-0251, para que o plano de incidentes funcione como o operador espera. Histórias 29 e 30.

**Blocked by:** None (can start immediately). Bloqueia F4-0259.

**Touches:** backend/src/Infrastructure/{Migrator,Data,Audit}/**, backend/src/Identidade/**, backend/src/Api/**, backend/*.catalog.txt, backend/tests/**, docs/runbooks/console-de-operacao.md, docs/agents/{identidade,auditoria}.md

**Nature:** objective

**tdd-scope:** required (seam: linha de comando do console e do migrador contra PostgreSQL real; regras puras em unitário)

**Status:** done

- [x] Migrador sem `OPERATOR_DB_PASSWORD` deixa o papel do console realmente sem login, inclusive quando ele já teve, e a mensagem diz o que aconteceu
- [x] Comando do console verifica a cadeia de auditoria de uma organização ou de todas, com código de saída diferente de zero se houver violação
- [x] Comando do console desativa a conta indicada, encerra as sessões dela e audita; não deixa a organização sem dono ativo
- [x] `revogar-sessoes` com conta inexistente responde erro e código diferente de zero
- [x] A linha de uso lista todos os comandos
- [x] Chave de assinatura ausente ou curta encerra o processo na partida, com mensagem clara e sem mostrar a chave
