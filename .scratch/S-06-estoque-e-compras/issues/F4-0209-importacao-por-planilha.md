# F4-0209: Importação por planilha

**What to build:** Importar insumos, fornecedores e saldos iniciais com prévia e erros por linha. História 43.

**Blocked by:** F4-0201

**Touches:** backend/src/Estoque/**, backend/migrations/**, frontend/app/src/features/estoque/**, backend/src/Compras/**, backend/migrations/**, frontend/app/src/features/compras/**

**Nature:** mixed

**Status:** done

- [x] Reimportar o mesmo arquivo não duplica
- [x] Saldo inicial entra como movimento, nunca direto no saldo
- [x] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe
