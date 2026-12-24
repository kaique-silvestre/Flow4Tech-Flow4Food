# 031. Financeiro: contas a receber e repasse da operadora

- Status: proposed
- Date: 2026-12-24

## Context
Venda por cartão ou vale não entra no caixa na hora: a operadora repassa depois, descontada de taxa. O dono precisa saber quanto e quando vai entrar, conferir com o extrato da maquininha e ver a diferença quando o repasse vem diferente (S-10, histórias 13 a 17).

## Decision
- **Método de pagamento** (`Pagamentos`) ganha operadora, taxa percentual em pontos-base, taxa fixa em centavos e prazo D+N (corridos ou úteis, sem feriados na primeira versão). Padrões de fábrica: crédito D+30, débito D+1, vale e vale-refeição D+30, Pix D+0, sem taxa. Rota `PUT /pagamentos/metodos/{id}/repasse` (`metodo-pagamento:gerenciar`, auditada).
- **Gera recebível** o pagamento por crédito, débito, vale ou vale-refeição, ou por método próprio com operadora; nunca dinheiro, Pix nem conta crédito. O evento `pagamento.registrado` leva as taxas e o prazo do método NO MOMENTO do registro; `Financeiro` não consulta `Pagamentos` (aresta `Financeiro -> Pagamentos` só pelo contrato do evento).
- **`contas_receber`**: um recebível por pagamento (`pagamento_id` único: reentrega não duplica), com bruto, taxa, líquido e previsto congelados; mudar a taxa do método não toca nos já gerados. Bruto = valor recebido do pagamento (a gorjeta fica fora). Taxa = percentual arredondado uma vez, meio para longe do zero, mais a fixa, nunca acima do bruto (regra pura em `Financeiro.Domain`).
- **Estorno** (`pagamento.estornado`) abate o bruto do recebível ainda aberto, recalcula a taxa com as taxas congeladas e cancela se nada sobra; recebível já baixado não muda. `contas_receber_abatimentos` (chave = id do estorno) torna a reentrega inofensiva.
- **Baixa** (`conta-receber:baixar`): lista de recebíveis, UM total recebido, data e conta financeira de destino. Lança o líquido previsto (`repasse`) e a diferença (`repasse-ajuste`, categoria do plano escolhida, obrigatória só quando há diferença) na mesma unidade de trabalho; o saldo sobe exatamente pelo recebido. Travas: recebíveis em ordem de id, conta, auditoria.
- **Agrupamento** por operadora e data prevista (`GET .../contas-a-receber/repasses`) para conferir com o extrato.
- Permissões `conta-receber:ver` (Gerente, Financeiro) e `conta-receber:baixar` (Financeiro). Fiado e avulsas ficam para o F4-0302 (a tabela já tem a origem).

## Consequences
- Recebível e taxa viram base do DRE (taxas de operadora) e do fluxo de caixa projetado.
- Evento antigo sem os campos novos não gera recebível (padrão `GeraRepasse = false`).

## Alternatives considered
- Consultar o método no consumidor: a taxa poderia mudar entre o registro e a entrega do evento.
- Baixa parcial por recebível: a maquininha deposita um total por dia; a diferença única é mais simples de conciliar.
