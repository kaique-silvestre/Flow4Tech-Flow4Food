# 023. Estoque e custo

- Status: accepted (ticket F4-0197; spec `.scratch/S-06-estoque-e-compras/spec.md`, itens *(proposta)* valem até o dono vetar)
- Date: 2026-12-08

## Context
O salão vende sem saber o que há na cozinha e no bar nem quanto custa o que vende. Compra-se em caixa, fardo e quilo e consome-se em unidade, grama e mililitro. Um grama custa menos de um centavo.

## Decision
- **Módulos.** `Estoque` (insumos, conversões, movimentos, saldo, reserva, ficha técnica, inventário, alertas, transferência) e, depois, `Compras`. Arestas: Compras e Comandas usam Estoque; Estoque usa Cardapio (declarada em `modules.dependencies.json` só quando o código a usar). O Cardapio não conhece o Estoque.
- **Quantidade** em decimal exato (`numeric(18,6)`) na unidade base do insumo (`un`, `g`, `ml`), que não muda depois de criado. Conversão só na entrada e na exibição; entrada com até 3 casas e até 1.000.000, então o produto cabe exato em 6 casas. Nunca ponto flutuante.
- **Embalagem** é por insumo (nome e quantidade na unidade base); kg e L são as únicas conversões embutidas.
- **Movimentos** append-only (sem UPDATE nem DELETE para a aplicação), com chave de idempotência e saldo após; o saldo materializado muda na mesma transação.
- **Custo.** Guarda-se quantidade e valor total em centavos por insumo e unidade (`estoque_saldos`); o custo médio é a razão, calculada na leitura, com uma regra só: centavos por `un`, `kg` ou `L`, arredondando o meio para longe do zero. Sem saldo positivo não há custo médio.
- **Regra do saldo (F4-0198, `RegrasDeSaldo`).** O valor pertence só ao que está em estoque: nunca é negativo e é zero quando a quantidade não é positiva. Entrada sem preço entra pelo custo médio; entrada que cobre saldo negativo só dá valor às unidades que sobram; saída leva a parte proporcional; estorno retira exatamente a quantidade e o valor do movimento, limitado por essas duas regras (imediatamente após o movimento, o saldo volta idêntico). O movimento grava a diferença entre o saldo antes e depois, então o saldo é sempre a soma.
- **Um só escritor:** `LivroDeEstoque` (Application). Ele trava os saldos em ordem de unidade e insumo, aplica a chave de idempotência (única por organização) e publica `estoque.movimentado`. Permissão, auditoria e as regras do insumo (inativo, sem controle) são de quem chama.
- **Conferência:** o consumidor de `estoque.movimentado` compara o saldo movido com a soma, marca a divergência, registra no log técnico e publica `estoque.saldo-divergente`. Não conserta e só olha o que se moveu.
- **Estorno manual** (`estoque:estornar-movimento`, gerente e dono) só desfaz entrada manual; o que nasce de compra ou venda é desfeito pela própria operação.
- **Compra à vista (F4-0201, módulo `Compras`):** registrar é receber; compra, entradas no estoque (tipo `entrada-compra`, chave `compra:{id}:{linha}`, origem `compra`), auditoria e o evento `compra.recebida` são uma unidade de trabalho. O comprador informa o valor total de cada linha. Insumo sem controle de estoque fica na compra sem gerar movimento. Preço de compra só sai do servidor com `compra:ver-precos`.
- **Ciclo da compra (F4-0202):** à vista e a prazo (com vencimento) entram na hora; agendada espera (`aguardando`) e é recebida em partes (`parcial`, `recebida`), com chave própria por recebimento; observação obrigatória quando vem a mais ou é encerrada faltando. Cancela-se só o que não foi recebido; o que entrou só é estornado (`compra:cancelar` para os dois): todas as entradas numa chamada ao livro, com o evento `compra.estornada`. O custo médio volta exato se nada se moveu depois; senão vale a regra de estorno do saldo. `compra.recebida` sai uma vez por recebimento, com o valor dele. Histórico de preços é da unidade da sessão.
- **Custo é dado sensível:** `estoque:ver-custo`; sem ela o servidor não envia o valor.
- **Reserva e baixa (F4-0200, `EstoqueDaComanda`):** o lançamento reserva na mesma unidade de trabalho (saldos travados em ordem estável, sempre antes de qualquer registro de auditoria) e congela no item os consumos e o custo; editar a quantidade escala o congelado. O fechamento converte em saída (`saida-venda`, `saida-cortesia`, `saida-brinde`, uma por item e insumo); cancelar e desfazer liberam; mover item leva a reserva. Item já baixado volta por `/comandas/itens/{itemId}/devolver-estoque` (`estoque:estornar-movimento`), que estorna as saídas e não mexe na conta. Reserva não é movimento: muda `estoque_saldos.reservado` pelo `LivroDeEstoque` e publica `estoque.reserva-alterada`. Estoque negativo permitido por padrão; `estoque.bloquear-sem-estoque` recusa o lançamento (409 `sem-estoque`).
- **Ficha (F4-0199, `RegrasDeFicha`).** Uma por produto, por adicional ou por sub-receita (nome, medida e rendimento), com perda no preparo por linha; sem linhas, deixa de existir. Ciclo é recusado ao salvar, com os escritores da organização serializados. Custo pelo custo médio da unidade da sessão, arredondado uma vez; insumo sem controle custa zero; insumo controlado sem saldo deixa o custo incompleto e a margem não é mostrada. Margem sobre o preço da unidade (sem promoção por horário), baixa abaixo de `estoque.margem-minima` (30%). Produção possível: o menor entre os insumos controlados, pelo disponível. A venda pede o consumo a `GestaoDeFichas.ConsumosAsync`.
- **Insumo nunca é apagado:** desativar mantém movimentos e auditoria.
- **Perfil estoquista** é um modelo de perfil (dado, `ModelosDePerfil`), como garçom, caixa e gerente; os perfis em código (`dono`, `conta`) não mudam.

## Consequences
O saldo sempre se explica pela soma dos movimentos e o custo não acumula erro de arredondamento. Trocar a unidade base exige outro insumo. O custo por grama não existe como número guardado: toda tela usa a regra de leitura.

## Alternatives considered
- Custo unitário em centavos guardado: perde valor abaixo de um centavo.
- Saldo só por soma na leitura: não permite travar a reserva.
- Reserva por evento assíncrono: duas comandas venderiam a mesma última unidade.
- Tabela de conversões entre quaisquer unidades: nada pede mais que embalagem, kg e L.
