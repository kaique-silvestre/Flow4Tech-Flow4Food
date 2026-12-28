# 040. Margem-alvo e histórico de preços

- Status: accepted
- Date: 2026-12-28

## Context
A S-12 ajuda o dono a decidir preço. Para isso ele precisa ver como cada preço chegou onde está (F4-0355) e quanto cada produto deveria render (F4-0356). A auditoria já guarda o antes e o depois, mas é uma trilha de segurança: fala de ações, não de preços, e tem permissão própria.

## Decision
- **Histórico em tabela própria do `Cardapio`** (`produtos_historico_precos`, migração 0820), só de acréscimo, gravada na mesma unidade de trabalho da mudança por todo caminho que muda preço de um produto existente: cadastro (preço normal, promoção, preço da unidade) e planilha. Cada linha diz quem, quando, de quanto, para quanto, qual preço e a origem. O simulador (F4-0359) usa a origem `simulador`, que a tabela já aceita.
- **Só mudança vira linha.** Criar o produto não é mudança, e salvar o mesmo preço não grava. Mudar só as datas da promoção grava, porque muda o que o cliente paga.
- **Começa vazio.** O passado não é reconstruído pela auditoria.
- **A regra é pura** (`RegrasDoHistoricoDePrecos`) e o preço da unidade trava a linha do produto antes de ler o valor atual, para que duas mudanças ao mesmo tempo formem uma sequência.
- **Ler pede `produto:gerenciar`** e mostra o que vale para toda a organização mais o preço da unidade da sessão, nunca o de outra unidade. No máximo as 100 mudanças mais recentes.
- **Margem-alvo (F4-0356): um percentual, resolvido na leitura.** Vale o do produto, senão o da categoria, senão o da categoria pai, senão o da casa (`RegrasDeMargem.Resolver`, pura). A tabela `margens_alvo` (migração 0830) guarda só o que alguém definiu; o da casa é a configuração em camadas que já existia, `estoque.margem-minima`, então a tela funciona sem configurar nada.
- **Um alvo só no sistema.** O aviso de margem baixa das fichas usa o mesmo alvo da aba "Lucro por produto", para as duas telas nunca discordarem.
- **A margem é calculada na leitura, por unidade**, com o custo médio e o preço da unidade, sem contar promoção. Compara-se o número com uma casa decimal, o mesmo que a tela mostra. Sem ficha, sem preço ou com custo incompleto não há margem, e a tela diz o que falta.
- **Mora no `Estoque`**, que já conhece ficha e custo e já depende do `Cardapio`; o contrário criaria um ciclo.
- **Aviso de lucro baixo (F4-0357): só o gatilho e a queda são guardados, nunca a margem** (migração 0840). Os consumidores do outbox (`AvisosDeMargem`) releem tudo sob uma trava por unidade e gravam a transição em `margem_quedas`; por isso entrega repetida, atrasada ou fora de ordem termina no mesmo lugar, e nada roda na transação da venda ou da compra.
- **Variação pequena não reavalia.** O custo do insumo é comparado com o da última avaliação (`margem_custos_referencia`), não com o anterior, então pequenas altas somam até passar de `margem.variacao-minima-percentual` (padrão 3). Diferença de até um centavo no total em estoque é arredondamento, não preço.
- **Custo desconhecido não abre nem fecha queda.** Insumo que acabou não quer dizer que o lucro voltou. A referência dele é esquecida, e a volta do insumo reavalia o produto.
- **Um aviso por unidade, com a contagem.** Só outra queda o torna novo; quando a conta diminui, só o texto muda. Sem e-mail, porque uma compra com vários itens mandaria um por item.
- **Área `margem` nasce desligada** (`LigadaPorPadrao` no catálogo de funcionalidades). Ver pede `margem:ver` e mudar pede `margem:configurar-alvo`; o alvo da casa segue pedindo `organizacao:configurar`.
- **Simulador (F4-0358): uma conta, nada gravado.** `POST /cardapio/margem/simulacao` é POST só porque o pedido leva uma lista; não muda estado e por isso não audita. Pede `margem:simular`, separada de aplicar (F4-0359).
- **O preço sugerido só arredonda para cima**, até a próxima terminação da casa (`margem.terminacao-do-preco`, ,90 por padrão), então nunca fica abaixo do alvo. No modo "chegar ao alvo", quem já está no alvo não muda.
- **Antes e depois usam o mesmo volume, o preço e o custo de hoje.** O volume vem das vendas do período (30 dias por padrão, até 92), sem cortesia nem brinde. Assim a diferença é só a do preço. Sem venda, mostra preço e margem e nenhum lucro.
- **A queda de vendas é informada pela pessoa**, nunca prevista, e vale só para o que mudou de preço. A tela diz também a maior queda que ainda compensa, arredondada para baixo.
- **O preço simulado mora no `Estoque` e o resultado no `Relatorios`**, que já lê as vendas e já depende do `Estoque`.
- **Aplicar (F4-0359) é o mesmo ato do cadastro, em lote.** `POST /cardapio/margem/precos` passa cada produto pelo caminho que já existia (`GestaoDoCardapio`), numa unidade de trabalho só: permissão, limite, histórico, auditoria e eventos iguais, com a origem `simulador`. Não há permissão nova. Um recusado desfaz todos, e a resposta diz quais e por quê, também no 403, porque a pessoa já vê esses preços.
- **Muda o preço que vale ali:** o da unidade, quando ela tem um; senão o normal, que vale em todas as unidades sem preço próprio. A tela diz isso antes de confirmar.
- **O pedido leva a versão e o preço que a pessoa viu.** O preço da unidade não muda a versão do produto, então só a versão não pegaria essa troca. Os produtos são travados sempre na mesma ordem.

## Consequences
- Um caminho novo que mude preço precisa chamar `IHistoricoDePrecosStore.RegistrarAsync`; nada no banco obriga.
- O alvo da casa é configuração em camadas (pode ser agendado ou herdado) e não publica evento: a mudança dele, e ligar a área, reavaliam a unidade inteira no próximo evento dela, na prática a próxima venda. A tela mostra na hora.
- Um caminho novo que mude ficha, alvo ou o controle de estoque de um insumo precisa publicar `MargemAReavaliar`.
- A importação do cardápio não tem desfazer, então não há origem para ele. Se um dia tiver, a volta do preço é uma mudança como outra.
- Preço de adicional (`opcoes`) não entra: o histórico é do produto.

## Alternatives considered
- Ler a auditoria: mistura permissões e obriga a tela a interpretar JSON de várias ações.
- Gatilho no banco: pega todo caminho, mas não conhece o usuário nem a origem.
- Guardar a margem calculada: ficaria velha a cada compra; a leitura já tem tudo em memória.
- Simular com o faturamento histórico no "antes": mistura promoção e preço antigo, e a diferença deixaria de ser só a do preço novo.
- Alvo por unidade para produto e categoria: mais uma escolha para uma necessidade que ninguém pediu. A unidade já pode ter o seu alvo da casa.
