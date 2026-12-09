# F4-0235: Importação de clientes, comissões em aberto e saldos pendentes

**What to build:** Reaproveita o importador da Fase 3 com modelo, mapeamento salvo, pré-visualização, confirmação, execução assíncrona e desfazer para as três entidades. Histórias 70 a 75.

**Blocked by:** F4-0223, F4-0226

**Touches:** backend/src/Clientes/**, backend/src/Equipe/**, backend/src/Financeiro/**, backend/src/Cardapio/** (motor compartilhado e leitor de planilha), backend/src/Api/**, backend/src/Permissoes/Application/ModelosDePerfil.cs, backend/migrations/0250_*, backend/modules.dependencies.json, backend/*.catalog.txt, backend/tests/**, docs/agents/salao.md, frontend/packages/api-client/**, frontend/app/src/features/clientes/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada contra PostgreSQL real; regras puras em unitário)

**Corte de escopo (decisão do agente, F4-0235 round 2):** mapeamento de colunas SALVO e execução ASSÍNCRONA foram cortados. No lugar: o cabeçalho aceita os nomes que o sistema antigo costuma usar (apelidos, sem caixa e sem acento) e a importação é síncrona dentro dos limites (1 MiB, 2000 linhas). Reabrir se a exportação real do legado exigir.

**Status:** done

- [ ] Nada é gravado antes da confirmação; linha inválida mostra o motivo
- [ ] Desfazer reverte criados e atualizados
- [ ] Arquivo com fórmula maliciosa, tipo falso ou acima do limite é recusado
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados; tela conforme o protótipo, com axe
