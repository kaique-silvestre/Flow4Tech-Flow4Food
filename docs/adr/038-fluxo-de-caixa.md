# 038. Financeiro: fluxo de caixa realizado e projetado

- Status: proposed
- Date: 2026-12-26

## Context
O dono precisa ver, por semana ou mês, o dinheiro que entrou e saiu (lançamentos) e o que ainda vai entrar e sair (contas a pagar e a receber abertas), com o saldo no começo e no fim, para saber se vai faltar caixa. S-10, histórias 28 a 31 (F4-0303).

## Decision
- **Consulta somente leitura dentro de `Financeiro`** (`GestaoDoFluxoDeCaixa`, regras puras em `RegrasDeFluxoDeCaixa`), sem tabela nem migração nova: lê o razão (`lancamentos_financeiros`), `contas_pagar` e as contas a receber pelo que já existe (`GestaoDeContasAReceber.ItensAsync`, que lê o fiado por `IConsultaDeFiado`). Nenhuma aresta de módulo nova. A transação vira somente leitura com `statement_timeout` de 15 s (`IContaFinanceiraStore.LimitarLeituraAsync`).
- **Rota** `GET /financeiro/fluxo-de-caixa?de&ate&agrupar=semana|mes&contaFinanceiraId` (`financeiro:ver`, nova; Gerente, Financeiro e dono). Padrão: de 30 dias atrás a 60 dias à frente; no máximo 366 dias (400 `invalido`). A unidade é sempre a da sessão: as contas vistas são as dela e as da organização; `contaFinanceiraId` fora disso = 404.
- **Saldo inicial** = saldo inicial das contas + lançamentos com data de caixa anterior a `de` (o mesmo cálculo do extrato). Realizado = lançamentos por data de caixa. Uma transferência entre duas contas do escopo some dos totais (as pernas se anulam); uma perna só (outra conta fora do escopo) conta como entrada ou saída.
- **Projetado** = saldo em aberto das contas a pagar, mais o saldo das contas a receber (repasse líquido, avulsa, fiado) previstas ou atrasadas, na data de vencimento; o que venceu antes de hoje é esperado HOJE (atrasado não some). Projeção sobre dia anterior a `de` (período começando no futuro) entra no saldo inicial.
- **Dia negativo**: o saldo corre dia a dia (realizado e projetado juntos); de hoje em diante, o dia que fecha abaixo de zero entra em `diasNegativos` e marca o período (`diaNegativo`); a tela diz com palavra e ícone. O passado nunca é marcado.
- **Origem de cada linha**: `itens` traz data, valor com sinal, `origem` (`conta-pagar`, `repasse`, `avulsa`, `fiado`; lançamentos: a origem do lançamento) e `origemId`, no máximo 2000 (`itensCortados`); os totais nunca são cortados.
- **Filtro por conta**: contas a pagar e a receber não têm conta financeira (a conta sai na baixa), então com `contaFinanceiraId` a projeção é omitida (`comProjecao: false`) e só o realizado aparece.

## Consequences
- A leitura soma por conta (uma consulta de extrato e uma de saldo por conta visível); aceitável para a quantidade de contas de uma casa.
- Sem agregado mensal: períodos longos leem o razão inteiro até o arquivamento (F4-0314 trata o frio).

## Alternatives considered
- Módulo `Relatorios` com aresta nova: o dado é todo do Financeiro; a aresta não compraria nada.
- Projetar por conta financeira escolhida na criação da conta a pagar: muda o modelo de dados e o fluxo de pagamento; fica para quando o dono pedir.
