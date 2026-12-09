# F4-0207: Transferência entre unidades

**What to build:** Transferir insumos de uma unidade para outra da mesma organização. História 42.

**Blocked by:** F4-0198

**Touches:** backend/src/Estoque/**, backend/migrations/**, frontend/app/src/features/estoque/**

**Nature:** mixed

**Status:** done

- [x] Saída e entrada na mesma unidade de trabalho, levando o custo
- [x] Unidade de outra organização é recusada
- [x] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe


## Decisões (o dono pode vetar)
- A saída é sempre da unidade da sessão. O destino precisa ter vínculo com quem transfere e `estoque:transferir` também lá; senão 403 com registro negado.
- Entra na outra unidade exatamente o valor que saiu; item sem custo na origem entra valendo zero.
- A regra `estoque.bloquear-sem-estoque` da origem também vale para transferir (compara com o disponível, descontada a reserva); desligada, o saldo pode ficar negativo.
- Sem estorno: desfaz-se transferindo de volta. Sem tabela nova (os dois movimentos têm a mesma origem), sem aceite no destino.
- Sem limite de valor. Modelos Gerente e Estoquista ganham a permissão; perfis já criados não mudam.
- Tela: botão Transferir na ficha do insumo, só quando há outra unidade.
