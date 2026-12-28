# F4-0357: Aviso quando o custo sobe e o lucro cai

**What to build:** Quando uma compra, ajuste ou ficha muda o custo além de um limite pequeno (3% por padrão), o sistema reavalia os produtos que usam o insumo, também por sub-receita. Mudança de preço ou de alvo também reavalia. Quem pode ver margem recebe um aviso só por unidade ("3 produtos passaram a dar pouco lucro"), que some quando voltam ao alvo. Histórias 5, 6, 7, 9, 100.

**Blocked by:** F4-0356

**Touches:** backend/src/Estoque/** (consumidor), backend/src/Notificacoes/**, backend/modules.dependencies.json (Estoque -> Notificacoes), backend/migrations, frontend/app/src/features/avisos/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0840..0849

**Status:** ready-for-agent

- [ ] Pelo caminho real do outbox: compra recebida muda o custo, abre a queda e avisa uma vez; a volta ao alvo encerra o aviso
- [ ] Entrega repetida e fora de ordem não duplica aviso nem deixa situação errada
- [ ] Variação abaixo do limite não reavalia; custo incompleto não avisa
- [ ] Nada disso roda na transação da venda ou da compra; área desligada não gera aviso
