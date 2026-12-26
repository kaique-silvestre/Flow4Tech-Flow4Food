# 027. Central de avisos

- Status: proposed
- Date: 2026-12-24

## Context
A fatia S-10 precisa avisar pessoas de fatos do financeiro (conta vencendo, atrasada) sem cobrar de quem não pode agir, sem vazar dado por e-mail e sem acoplar os módulos. Não havia módulo de notificações (F4-0305).

## Decision
- **Módulo `Notificacoes`** sem dependência de outro módulo. Quem dispara depende dele (`"Financeiro": [..., "Notificacoes"]`) pela porta `IAvisos` (`PublicarAsync`, `ResolverAsync`); ela entra na unidade de trabalho em curso e nunca abre outra.
- **Um aviso por pessoa** (`avisos`): natureza `acao` (some quando o fato se resolve) ou `aviso`; gravidade, área, link, lida, resolvida. A chave `fato|tipo` é única por pessoa: o mesmo fato e tipo avisam uma vez (dispara na transição, não a cada rodada). Cada estágio de vencimento é um tipo próprio; o estágio novo resolve a Ação dos anteriores.
- **Destinatários**: quem pode agir (a permissão do tipo, decidida pelo `IAuthorizationEngine` no escopo da unidade, por um adaptador no Api) recebe a Ação. Quem não pode só recebe o Aviso, e só se um perfil dele foi ajustado para receber (`notificacao:destinatarios-definir`, tabela `aviso_destinatarios` por perfil). Tipo obrigatório (atrasada) ignora o ajuste.
- **Canais**: o sino lê as tabelas (`/avisos`, contadores Ações abertas e Avisos não lidos), o fluxo SSE (`/avisos/fluxo`) empurra os contadores; e-mail pela porta `IEnviadorDeEmail` da Identidade, só para quem ganhou uma Ação nova, com assunto fixo por tipo e corpo genérico: nunca valor, descrição nem nome de cliente. A chave do Resend (adaptador de produção) é ação do dono; sem ela vale o adaptador de desenvolvimento.
- **Vencimentos**: rodada em segundo plano (`Flow4Tech:Financeiro:VencimentosSegundos`, padrão 600, 0 desliga) por unidade que já vendeu; pagar ou cancelar a conta resolve a Ação para todos.
- **Repasse e fiado (F4-0306)**: a mesma rodada avisa repasse previsto e não baixado e fiado vencido, e resolve a Ação do que deixou de estar atrasado (`ResolverAusentesAsync`, por tipo e unidade); a baixa, o estorno total e a quitação (`fiado.quitado`) resolvem sem esperar a rodada. Fiado quitado em outra unidade resolve na rodada seguinte.
- **Tipo que só informa** (`SoInforma`: conta paga, conta recebida): todos os destinatários recebem o Aviso, nunca a Ação, e por isso sem e-mail; vai só a quem registrou a conta, e não quando foi a própria pessoa que pagou ou recebeu.
- **Avisos da operação** (F4-0329: pedido pronto, item recusado): `AssuntoDoEmail` nulo no catálogo = o tipo nunca manda e-mail, porque o fato vale por minutos. Quando o fato acaba (entregue, desfeito, cancelado), quem publicou chama `IAvisos.EncerrarAsync(tipo, fato)`: a Ação fica resolvida e o Aviso sai da lista e do contador. `PedidoDeAviso.PodeRepetir` deixa o mesmo fato avisar de novo depois de encerrado (pronto, voltou, pronto); sem ele vale o padrão, um aviso por fato.
- Toda pessoa tem `notificacao:ver-proprios` (perfil de fábrica `conta`); `notificacao:destinatarios-definir` é só do dono até o dono distribuir.

## Consequences
O núcleo recebe os avisos das demais áreas depois, só com novos tipos. Estornar um pagamento não reabre a Ação (a chave já existe). Unidade que nunca vendeu não entra na rodada.

## Alternatives considered
Gravar o aviso por perfil e não por pessoa (não dá lida individual). Consumidor de outbox em vez de chamada direta ao pagar (mais peças para o mesmo efeito na mesma transação).
