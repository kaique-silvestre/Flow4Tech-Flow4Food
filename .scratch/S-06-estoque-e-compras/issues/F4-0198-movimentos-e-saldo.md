# F4-0198: Movimentos e saldo

**What to build:** O estoquista dá entrada manual com motivo, vê saldo e extrato por insumo e estorna um movimento. Histórias 8 a 12.

**Blocked by:** F4-0197

**Touches:** backend/src/Estoque/**, backend/migrations/**, frontend/app/src/features/estoque/**

**Nature:** mixed

**Status:** ready-for-agent

- [ ] Movimento não pode ser editado nem apagado pelo usuário da aplicação; repetir a chave de idempotência não duplica
- [ ] Saldo igual à soma dos movimentos e custo médio coerente (propriedades); conferência automática avisa divergência
- [ ] Entrada concorrente no mesmo insumo não perde valor
- [ ] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe
