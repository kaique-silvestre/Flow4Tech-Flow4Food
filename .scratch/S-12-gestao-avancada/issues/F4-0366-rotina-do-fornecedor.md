# F4-0366: Rotina do fornecedor e fornecedor preferido

**What to build:** O cadastro do fornecedor ganha dias de entrega, horário limite, antecedência, condição de pagamento e se o pedido mostra preços; a ficha diz "Pedir até amanhã, 16h". O insumo ganha o fornecedor preferido. Nada disso é obrigatório. Histórias 44, 45.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Compras/**, backend/src/Api/**, frontend/packages/api-client, backend/migrations, frontend/app/src/features/compras/**, frontend/app/src/features/estoque/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0930..0939

**Status:** done

- [x] Próximo prazo e próxima entrega em regra pura com FsCheck, no fuso da unidade
- [x] Sem preferido e com um só fornecedor ligado, vale ele; com vários, "sem fornecedor preferido"
- [x] Fornecedor desativado deixa de ser preferido
- [x] Importação e exportação de fornecedores continuam funcionando. O sistema não tem exportação de fornecedores; provado na importação por planilha, com desfazer
