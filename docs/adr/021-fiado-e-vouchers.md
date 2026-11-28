# 021. Fiado e vouchers: saldo por cliente

- Status: proposed (ticket F4-0149; as decisões marcadas "decisão do agente" esperam a confirmação do dono; a recusa de anonimizar quem deve é decisão do dono)
- Date: 2026-11-28

## Context
O S-05 (história 18, critério 8) pede vender fiado e emitir voucher com saldo por cliente. Os métodos de pagamento `conta-credito` e `vale` existiam desativados desde o 2A (A9). O saldo não pode ficar indevidamente negativo, inclusive com vendas simultâneas e depois de estornos. Decisões do dono (2026-11-28): o limite de fiado é por cliente e começa em zero; quem tem a permissão de vender fiado vende (decide o motor, nunca o nome do perfil); a validade do voucher é opcional e o uso parcial é permitido.

## Decision
O saldo mora no módulo `Pagamentos` (aresta nova `Pagamentos -> Clientes`), porque vender é uma linha de pagamento e quitar movimenta o caixa; `Clientes` continua sem dependência e responde só se o cliente pode ser usado (`IConsultaDeVinculo`) e o nome (`IConsultaDeNomes`).

- **Dados** (migração 0060, tenant, RLS exata): `contas_fiado` (limite e dívida, `CHECK dívida >= 0`), `vouchers` (`CHECK 0 <= saldo <= emitido`; a aplicação só altera a coluna do saldo) e os históricos imutáveis `lancamentos_fiado` e `lancamentos_voucher` (só SELECT e INSERT).
- **Concorrência.** Todo saldo que vai mudar é lido pelo `FOR UPDATE` da sua linha, num comando próprio, e a regra pura (`ContaDeFiado`, `Voucher` em `Pagamentos.Domain`) decide sobre o que foi lido; a segunda venda espera e vê o que a primeira gravou. Ordem única de travas em recebimento, estorno e quitação: contas de fiado (por id do cliente), vouchers (por id), linha do turno, trilha de auditoria. Por isso o recebimento passou a travar o turno antes de gravar as linhas (antes era depois da auditoria).
- **Vender** é uma linha de `POST /comandas/{id}/recebimentos` com `clienteId` (fiado) ou `voucherId` (voucher), sem gorjeta. `fiado:vender` é perguntado ao motor no caso de uso, com os centavos medidos no servidor (uma regra de perfil pode limitar por valor ou teto diário); usar um voucher pede só as permissões de receber (decisão do agente).
- **Cliente anonimizado ou com consentimento revogado** não compra fiado, não recebe nem usa voucher e não tem o limite aumentado (ADR-017: nada novo). Quitar, estornar e baixar o limite continuam possíveis (decisão do agente).
- **Quem deve não é anonimizado** (decisão do dono, 2026-11-28): `POST /clientes/{id}/anonimizar` responde 409 `fiado-em-aberto` ("Quite o fiado antes de anonimizar.") sem gravar nada, e, como as outras recusas de regra, sem registro de auditoria (só a negação de permissão é auditada). Saldo de voucher não é dívida e não impede: o voucher fica gravado e não pode mais ser usado. `Clientes` pergunta pela sua própria porta (`IPendenciaDoCliente`), que `Pagamentos` responde TRAVANDO a conta de fiado do cliente (criando-a zerada se não houver) até o fim da unidade de trabalho. A venda e o aumento de limite leem a situação do cliente DEPOIS de travar a mesma conta: quem chega por segundo vê o que o primeiro gravou. A dívida só cresce por venda; estorno, cancelamento e quitação só a diminuem, então nada a reabre depois da anonimização.
- **Validade** é o último dia operacional da unidade em que o voucher vale (inclusive); sem data, não vence. O voucher vale em qualquer unidade da organização (decisão do agente).
- **Quitar** (`fiado:receber`, decisão do agente): de 1 centavo até a dívida (sem troco e sem saldo adiantado), por método ativo que não seja fiado nem voucher; exige turno aberto quando a unidade exige; dinheiro entra na gaveta e todo método entra no esperado por método do turno. O id nasce no cliente: repetir não duplica. Não há estorno de quitação.
- **Estorno** (F4-0145) de pagamento fiado abate a dívida; de voucher devolve o saldo (mesmo vencido, sem torná-lo utilizável), na mesma unidade de trabalho, antes do limite do estorno ser perguntado. Se a dívida atual for menor que o valor estornado (já foi quitada), o estorno é recusado (409 `divida-menor-que-estorno`) (decisão do agente).
- **Emitir voucher** não movimenta dinheiro: é crédito dado pela casa, com motivo obrigatório (decisão do agente).
- **Perfis modelo** (decisão do agente): Caixa e Gerente recebem `fiado:ver|vender|receber` e `voucher:ver`; só o Gerente (e o dono) recebe `fiado:definir-limite` e `voucher:emitir`. Os métodos seguem inativos: a organização os liga em `metodo-pagamento:gerenciar`.

## Consequences
A dívida e o saldo do voucher batem com o histórico por construção. Fica de fora, para o dono decidir: vencimento e atraso do fiado; baixa de dívida perdida; estorno de quitação (um recebimento errado não se desfaz); saldo adiantado do cliente (o que permitiria estornar venda já quitada); venda de voucher por dinheiro (entrada no caixa), cancelamento de voucher emitido errado e código curto para digitar; fiado ligado ou desligado por unidade; e exigir telefone e documento para liberar fiado. Quem deve e pede o esquecimento (LGPD) precisa quitar antes; sem baixa de dívida perdida, uma dívida incobrável segura o cadastro. `POST /clientes/{id}/vouchers` e `PUT .../fiado/limite` usam permissão simples: uma regra de perfil com limite de valor nelas é negada.

## Alternatives considered
- **Módulo novo de crédito.** Precisaria de Caixa e Clientes e seria chamado por Pagamentos a cada linha: o mesmo grafo com mais quatro projetos e uma porta só para um chamador.
- **Saldo no módulo Clientes.** Quitar movimenta o caixa; Clientes passaria a conhecer Caixa e dinheiro.
- **`UPDATE` condicional (`divida + valor <= limite`) sem trava explícita.** Seguro, mas a regra viveria no SQL, fora dos testes de propriedade, e a recusa não diria o motivo (vencido ou sem saldo).
- **Saldo calculado pela soma do histórico.** `FOR UPDATE` e soma no mesmo comando leem o retrato de antes da espera (F4-0065); o saldo materializado com trava é mais simples.
- **Estornar venda quitada deixando a dívida negativa.** Seria um crédito do cliente sem regra de uso; recusado até o dono decidir.
