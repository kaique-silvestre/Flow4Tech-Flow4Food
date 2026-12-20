# F4-0256: Roteiro de virada e reversão

**What to build:** Roteiro D-7 a D+3 com responsável, verificação, ponto de não retorno e critério de volta, mais a exportação de comandas e pagamentos do período. Histórias 38 a 41 e 43.

**Blocked by:** F4-0098, F4-0250, F4-0255

**Touches:** docs/runbooks/virada.md, backend/src/Relatorios/**, backend/src/Api/**, backend/tests/**

**Nature:** mixed

**tdd-scope:** required (seam: rota HTTP autenticada ou linha de comando contra PostgreSQL real; regras puras em unitário)

**Status:** done (ensaio local com dados sintéticos; falta o ensaio em staging e as lacunas do dono no roteiro)

- [x] Exportação traz cada comanda e pagamento do período e fecha ao centavo
- [x] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; catálogos de permissão e auditoria atualizados
- [x] Ensaio local do roteiro completo registrado com tempos
