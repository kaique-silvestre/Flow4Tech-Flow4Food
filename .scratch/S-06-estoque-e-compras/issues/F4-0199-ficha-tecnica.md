# F4-0199: Ficha técnica

**What to build:** O dono monta a ficha de um produto e de seus adicionais, com sub-receitas e rendimento, vê custo, margem baixa e quantas unidades dá para produzir. Histórias 19 a 21, 23, 24 e 26.

**Blocked by:** F4-0198

**Touches:** backend/src/Estoque/**, backend/migrations/**, frontend/app/src/features/estoque/**, frontend/app/src/features/cardapio/**

**Nature:** mixed

**Status:** done

- [x] Ciclo entre sub-receitas é recusado ao salvar
- [x] Produção possível é o mínimo entre os insumos; produto sem ficha mostra 'sem ficha' e vende normalmente
- [x] Custo e margem ocultos sem a permissão
- [x] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe

Obs.: o teto do JS total (bundle) estoura em 2686 bytes; subir o limite depende do dono.
