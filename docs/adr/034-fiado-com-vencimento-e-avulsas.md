# 034. Financeiro: fiado com vencimento e contas a receber avulsas

- Status: proposed
- Date: 2026-12-24

## Context
O fiado (ADR-021) é um saldo por cliente; o dono precisa saber desde quando cada venda fiada está em aberto e quando vence, e lançar à mão o que a casa tem a receber fora de venda (evento fechado, voucher corporativo, aluguel de espaço). S-10, histórias 18, 19, 21 e 22.

## Decision
- **Vencimento do fiado** fica em `Pagamentos`: `lancamentos_fiado.vencimento_em` (só vendas novas) = dia operacional da venda + prazo. Prazo: exceção do cliente (`contas_fiado.prazo_dias`, `PUT /clientes/{id}/fiado/prazo`, `fiado:definir-limite`, auditada) ou o padrão da organização (`fiado.prazo-dias`, 30, camada Organização, ADR-013). O vencimento é fixado na venda: mudar o prazo depois não move venda já feita. O histórico é append-only: venda antiga fica com `NULL` e o leitor calcula dia civil da compra + prazo vigente do cliente (ou o padrão).
- **O que cada venda ainda deve**: a dívida é um saldo por cliente, então o pago (quitações e estornos = vendas menos a dívida atual) cobre as vendas mais antigas primeiro (regra pura `RegrasDeVencimentoDoFiado.EmAberto`; soma exata da dívida). Aproximação: um estorno abate a venda mais antiga, não a do pagamento estornado.
- **`Financeiro` lê o fiado por `IConsultaDeFiado`** (contrato público de `Pagamentos.Application`, dentro da unidade de trabalho do chamador); nada de fiado é copiado para `contas_receber`. A quitação continua pela rota do cliente (`fiado:receber`), nunca pela de recebíveis.
- **Avulsa** é linha de `contas_receber` (`origem = 'avulsa'`): descrição, categoria de RECEITA do plano, valor (bruto = líquido, sem taxa), vencimento (`previsto_em`), `recebido_centavos`. Baixa total ou parcial por `contas_receber_recebimentos` (append-only), cada uma lança na conta financeira na categoria da avulsa (`origem = 'conta-receber'`); zera o saldo = `baixada`. Cancelar exige motivo e só vale para a avulsa aberta sem nada recebido (`409 com-recebimento` senão). Travas: recebível, conta, auditoria.
- **Lista unificada** `GET /financeiro/contas-a-receber/todas`: repasse, avulsa e fiado com situação lida (`prevista`, `atrasada`, `recebida`, `cancelada`; atrasada = aberta com vencimento antes de hoje), origem, vencimento, dias de atraso e totais por situação em centavos. A lista antiga (`/financeiro/contas-a-receber`) segue só com repasses.
- Permissões: nova `conta-receber:criar` (criar e cancelar avulsa; Financeiro e dono); receber avulsa usa `conta-receber:baixar`; ler usa `conta-receber:ver`.

## Consequences
- A migração 0580 também restaura os valores `turno-caixa` e `fiado` na regra de origem de `lancamentos_financeiros` (0560 a havia sobrescrito sem eles).
- A lista de fiado lê o histórico inteiro da organização (sem paginação); aceitável no volume atual, a reavaliar com o arquivamento.
- Receber avulsa não tem chave de idempotência do cliente: um duplo clique vira dois recebimentos até o saldo acabar (o excedente é recusado).

## Alternatives considered
- Parcelas de fiado em tabela própria: duplicaria o saldo de ADR-021; a alocação pelo mais antigo dá a mesma leitura sem segunda fonte.
- Reescrever vencimento no histórico antigo: o histórico é imutável por privilégio.
