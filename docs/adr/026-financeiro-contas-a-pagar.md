# 026. Financeiro: contas a pagar

- Status: proposed
- Date: 2026-12-09

## Context
A paridade com o sistema antigo exige contas a pagar (S-07, F4-0223): conta avulsa com categoria e anexo, parcelas, recorrência mensal, pagamento total ou parcial, estorno e cancelamento. O dinheiro que sai precisa de separação de funções e de limite, e nada pode ser apagado.

## Decision
- **Módulo `Financeiro`** (Domain, Application, Infrastructure, Interface), sem dependência de outro módulo por ora (`modules.dependencies.json`: `"Financeiro": []`). Compras, Caixa e Equipe passam a chamá-lo por contrato público nos tickets seguintes.
- **Conta é uma linha por parcela.** Parcelar divide o total em partes que somam exatamente o total (o resto vai, um centavo por vez, às primeiras). Recorrência mensal grava até 24 contas de uma vez com o mesmo valor, sem tarefa de fundo; a mesma `grupo_id` liga as linhas. Vencimento é data civil, contado a partir do primeiro (31/01, 28/02, 31/03).
- **Atrasada não é gravada**: é conta aberta com vencimento anterior a hoje; "hoje" é a data civil do fuso padrão da plataforma (`America/Sao_Paulo`, ADR-013) até o fuso da unidade ser persistido.
- **Pagar** é total ou parcial, exige `conta-pagar:pagar` (limitada por valor e teto diário, decidida no handler com o saldo e o valor do servidor, dentro da unidade de trabalho que reserva o teto) e trava a linha da conta (`FOR UPDATE`) antes de ler o saldo: dois pagamentos simultâneos do mesmo saldo gravam um só. Pagamento e estorno são append-only; o estorno fica ao lado do pagamento e reabre a conta. Editar (`conta-pagar:editar`) não paga; cancelar (`conta-pagar:cancelar`) exige motivo e conta sem pagamento ativo.
- **Anexo**: PDF, PNG ou JPEG até 512 KiB, tipo conferido pelo conteúdo, em base64 no JSON (como o ADR-024), `bytea` sob RLS sem UPDATE nem DELETE; até 5 por conta.
- **Categoria de despesa** por organização, com o conjunto inicial (insumos, aluguel, energia, pessoal, impostos, outros) criado na primeira leitura.

## Consequences
- O DRE (F4-0226 em diante) lê `contas_pagar_pagamentos` por categoria sem tocar em outro módulo.
- Recorrência não é infinita: depois de 24 meses o financeiro cria de novo.
- O banco cresce até 512 KiB por anexo e produção não tem backup (ver `docs/agents/project.md`).

## Alternatives considered
- Uma conta com lista de parcelas dentro: lista, filtro e situação por vencimento ficam mais difíceis; uma linha por parcela mantém a consulta simples.
- Recorrência por regra com ocorrências calculadas: exige tarefa de fundo e estado a reconciliar sem ganho para o piloto.
- Estorno como edição do pagamento: perderia o histórico exigido pela história 34.
