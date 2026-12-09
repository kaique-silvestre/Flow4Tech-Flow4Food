# F4-0206: Inventário

**What to build:** Contagem às cegas pelo celular, comparação com o saldo e ajuste após aprovação. Histórias 38 e 39.

**Blocked by:** F4-0198

**Touches:** backend/src/Estoque/**, backend/migrations/**, frontend/app/src/features/estoque/**

**Nature:** mixed

**Status:** done

- [x] Quem contou não aprova a própria contagem (salvo a configuração de autoaprovação)
- [x] Ajuste respeita o limite de valor e considera movimentos feitos durante a contagem
- [x] Rotas novas: sessão, permissão, auditoria na mesma unidade de trabalho e testes de permitido, negado e outra organização; contrato regenerado; tela conforme o protótipo, com axe

## Decisões (o dono pode vetar)
- A linha guarda o saldo do instante em que foi salva; o ajuste é contado menos esse saldo, somado ao saldo atual. Compara com o saldo físico (a reserva só é mostrada a quem aprova).
- Uma contagem não decidida por unidade. Item não contado não muda.
- Quem abriu, contou ou enviou não aprova, nem o dono, salvo `estoque.permitir-autoaprovacao-de-inventario`.
- Limite: `estoque:ajustar` mede a soma dos valores absolutos movidos; modelo Gerente com R$ 500,00. Item sem custo médio vale zero.
- Tela em `/gestao/inventario`, aberta por botão no Estoque.
