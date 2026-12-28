# F4-0374: Perguntar sobre os dados da casa

**What to build:** "Quanto vendi ontem?", "que mesas estão abertas?", "o que está acabando?": o assistente consulta vendas, comandas, cozinha, estoque, compras, caixa, contas e DRE, com o número certo e o atalho para a tela de origem. Só usa o que a pessoa já pode ver, na unidade em que está. O dono liga e desliga categorias de dado. Histórias 66, 68 a 70, 81, 98.

**Blocked by:** F4-0373

**Touches:** backend/src/Assistente/**, backend/src/Api/** (ferramentas), backend/tests/Architecture, frontend/app/src/features/assistente/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 1010..1019

**Status:** ready-for-agent

- [ ] O executor decide a permissão antes de cada consulta; ferramenta sem permissão declarada reprova no teste de arquitetura
- [ ] Dono, garçom e contador recebem só o que cada um vê na rota equivalente; organização e unidade nunca vêm do modelo
- [ ] Dados pessoais de clientes, nome da comanda e observações não saem para o provedor (conferido no que o provedor simulado recebeu)
- [ ] Nome de produto com instrução escondida não muda ferramentas nem permissões
- [ ] Ferramenta desconhecida, argumento inválido e mais de 8 consultas são recusados
- [ ] Cada consulta auditada, sem o texto da conversa
