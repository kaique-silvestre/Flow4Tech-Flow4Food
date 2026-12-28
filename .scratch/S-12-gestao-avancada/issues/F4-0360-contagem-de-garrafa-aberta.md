# F4-0360: Contar garrafas fechadas e a aberta

**What to build:** Na contagem do estoque, um insumo em ml com embalagem ganha "Tem garrafa aberta?". A pessoa informa as fechadas e o nível da aberta (cheia, 3/4, metade, 1/4) ou os ml, e vê o total antes de salvar. Quem não usa conta como hoje. Histórias 24, 25, 26.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Estoque/** (contagens), backend/src/Api/**, frontend/packages/api-client, frontend/app/src/features/estoque/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0870..0879

**Status:** ready-for-agent

- [ ] Conversão em regra pura com FsCheck, exata em decimal
- [ ] A contagem continua cega: não revela o saldo esperado
- [ ] Insumo em unidade ou grama, ou sem embalagem, não mostra a opção
- [ ] Contagem, envio e aprovação seguem iguais; e2e com garrafa aberta
