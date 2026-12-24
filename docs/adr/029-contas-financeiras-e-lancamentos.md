# 029. Financeiro: contas financeiras e lançamentos

- Status: proposed
- Date: 2026-12-24

## Context
O financeiro sabe o que sai (contas a pagar, ADR-026) mas não onde está o dinheiro. A fatia S-10 precisa de saldo por conta (caixa, banco, carteira de operadora), extrato conferível com o banco e transferência entre contas, sem perder a regra de que nada financeiro é apagado e que dinheiro tem limite e separação de funções (ADR-006).

## Decision
- **`contas_financeiras`** (tipo caixa|banco|operadora; `unidade_id` nulo = conta da organização) e **`lancamentos_financeiros`**, append-only (sem UPDATE nem DELETE para a aplicação), partida única: valor com sinal em centavos, data de competência e do caixa, categoria do plano, unidade como centro de custo, origem tipada (`conta-pagar`, `conta-pagar-estorno`, `transferencia`, `avulso`) e chave de idempotência única por organização. Ambas sob RLS.
- **Saldo materializado** em `contas_financeiras.saldo_centavos`, mudado só na mesma transação do lançamento, com a linha da conta travada (`FOR UPDATE`). A conferência é soma × saldo (`IContaFinanceiraStore.DivergentesAsync`): saldo = saldo inicial + soma dos lançamentos. O saldo inicial é um número com data, não um lançamento; o passado fica coberto por ele. O extrato calcula o "saldo após" em ordem (data do caixa, criação, id) a partir do saldo antes do período.
- **Ordem de travas** (nunca invertida): conta a pagar, contas financeiras em ordem de id, teto cumulativo do limite, auditoria. Transferência cruzada A→B e B→A trava as duas contas em ordem de id e por isso não dá impasse.
- **Pagar** conta a pagar exige `contaFinanceiraId` (conta ativa da unidade ou da organização) e lança a saída na mesma unidade de trabalho; **estornar** lança o inverso na mesma conta, mesmo desativada, nunca apaga. Pagamentos anteriores ficam sem conta e fora do saldo.
- **Transferência** é um par de lançamentos com o mesmo `grupo_id`. `conta-financeira:transferir` é limitada (valor e teto diário): a rota pede só `conta-financeira:ver` e o handler pergunta ao motor com o valor do servidor, depois de travar as contas, dentro da unidade de trabalho que reserva o teto; recusa devolve 403 vazio e é auditada à parte.
- **Escopo**: quem está numa unidade vê as contas dela e as da organização; conta de outra unidade responde como id desconhecido. Conta desativada sai da lista e não recebe lançamento; o histórico fica.
- Permissões: `conta-financeira:ver`, `:gerenciar`, `:lancar`, `:transferir` (limitada). Modelo Gerente: ver, lançar e transferir até R$ 5.000,00 por transferência; modelo Financeiro: as quatro.

## Consequences
- O DRE e o fluxo de caixa leem lançamentos sem tocar em contas a pagar; baixas de repasse e fechamento de turno só precisam lançar na conta.
- Todo cliente do pagamento de conta passa a enviar a conta financeira (quebra do contrato da rota de pagar, por ser o objetivo).
- O saldo pode ficar negativo (descoberto de banco é real); nenhuma regra o impede.

## Alternatives considered
- Saldo só calculado por soma: correto, mas lento em contas antigas e sem ponto de trava para a concorrência.
- Partida dobrada agora: o modelo comporta (origem e contrapartida guardadas), sem pagar o custo antes de precisar.
- Saldo inicial como lançamento: exigiria data anterior a todo o resto e confunde o extrato.
