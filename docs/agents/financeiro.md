# Financeiro, avisos e relatórios longos (S-10, Fase 7)

O que não está no código: as regras que atravessam módulos. Detalhe e motivo em cada ADR.

## Onde está o dinheiro (ADR-029)
- `lancamentos_financeiros` só recebe INSERT. `contas_financeiras.saldo_centavos` muda na MESMA transação do lançamento, com a linha da conta travada; saldo = saldo inicial + soma dos lançamentos. Corrigir é lançar o inverso.
- Ordem das travas: conta a pagar ou recebível, contas financeiras em ordem de id, teto do limite, auditoria.
- Todo lançamento tem `chave` única por organização (`turno-caixa:<id>`, `repasse:<lote>`): é ela que torna a reentrega do outbox inofensiva. Origem nova: acrescente ao CHECK `lancamentos_financeiros_origem_check` repetindo TODAS as origens (a 0560 derrubou duas e a 0580 teve de devolver).
- Turno fechado e quitação de fiado em dinheiro entram na conta caixa da unidade. Sem conta caixa, ou quitação por outro método, o valor vai para `lancamentos_pendentes`; não existe tela nem rotina que reprocesse.

## A receber (ADR-031, ADR-034)
- Três origens numa lista só (`GET /financeiro/contas-a-receber/todas`): `repasse` (nasce do evento `pagamento.registrado`, com taxa e prazo congelados na venda), `avulsa` e `fiado` (lido de `Pagamentos` por `IConsultaDeFiado`, nunca copiado). Situações da lista: `prevista`, `atrasada`, `recebida`, `cancelada` (as gravadas são `aberta`, `baixada`, `cancelada`; a rota recusa estas com 400). A lista para em 500 itens (`itensCortados`), abertas primeiro; os totais contam todas (F4-0350). O calendário usa `DoCalendarioAsync`: uma marca de repasse por operadora e dia, não uma por pagamento. `/financeiro/contas-a-receber` devolve só repasse.
- Fiado se quita em `fiado:receber`, não na baixa de recebíveis.
- D+N útil pula fim de semana, não feriado.

## Fluxo de caixa e DRE (ADR-038, ADR-026)
- Fluxo: realizado = lançamentos; projetado = contas abertas por vencimento, e o vencido conta HOJE. Com uma conta escolhida não há projeção.
- DRE: receita e CMV sempre por competência; o regime (`caixa` ou `competencia`) muda só as despesas. Taxa de operadora entra no dia UTC em que o recebível nasceu. Comanda fechada antes da migração 0590 tem desconto zero até reconstruir a base de leitura. Nenhuma rota grava `contas_pagar.competencia`; sem ela vale o vencimento.

## Orçamento (F4-0370)
- Um teto por unidade, mês e categoria (`orcamentos`); vazio é ausência de linha, nunca zero. O gasto não é guardado: sai da mesma leitura do DRE por competência (`IDespesasPagasStore.LinhasAsync`), com rateio, e por isso CMV e deduções ficam de fora.
- `RegrasDeOrcamento.Faixa` (0, 80, 100) decide pelo centavo exato, não pelo percentual arredondado: use-a em aviso e tela.
- A área `orcamento` nasce desligada (`LigadaPorPadrao: false` no `CatalogoDeFuncionalidades`) e se liga na Control Tower. No app, área que nasce desligada usa `ligadaComCerteza`, que não a mostra enquanto a resposta não chega.
- Aviso em 80% e 100% (F4-0371): toda escrita de conta a pagar, rateio ou teto publica `financeiro.despesas-mudaram` (unidade e mês, nunca valores) de dentro do store; caminho novo que grave `contas_pagar` por fora dele tem de publicar também. `AvisosDeOrcamento` relê os números e publica ou encerra `orcamento.perto-do-limite` e `orcamento.estourado`: um por faixa, mês e categoria. O que já foi encerrado não volta se a categoria cruzar a mesma faixa outra vez no mês. Unidade com a área desligada não recebe; ligar a área não avisa o passado, só a próxima mudança.

## Relatórios longos (F4-0307)
- `relatorio_mes`: uma linha por unidade e mês encerrado, seções em jsonb. `POST /relatorios/periodo` responde 200 até 62 dias e 202 acima disso; o pedido é da pessoa que pediu (outra recebe 404) e expira.
- Os relatórios antigos e o DRE continuam lendo os dias, com teto de 366 dias.
- Mês `congelado` (arquivado) faz `POST /relatorios/reconstruir` responder 409 `mes-arquivado`.

## Avisos (ADR-027)
- Publique por `IAvisos` dentro da unidade de trabalho do fato; `fato|tipo` é único por pessoa. Ação some quando o fato se resolve; Aviso, não.
- E-mail nunca leva valor, descrição nem nome de cliente. Sem a chave do provedor, vale o adaptador de desenvolvimento (não envia).

## Pacote do contador e exportação (F4-0316, F4-0314)
- ZIP mensal na camada fria, válido por 7 dias. Sem `COLD_STORAGE_MASTER_KEY` a rota responde 503. A nota de compra entra pelo mês da IMPORTAÇÃO (UTC), não da emissão.
- O pacote de um mês arquivado é igual ao de antes: ele lê a base de leitura e o financeiro, que não são arquivados (`R10_PacoteDoContador_*`).
- Exportar outra lista: implemente `IListaExportavel` e registre na DI; a neutralização de fórmula é a de `EscritorDePlanilha`, nunca outra.

## Testes
Critério de saída da fase: `dotnet test backend/tests/Flow4Tech.Tests --filter "FullyQualifiedName~R10_"`. Medição de volume: `docs/runbooks/carga.md`.

Critério de saída da fase 8: `--filter "FullyQualifiedName~R11_"` (`CriterioDeSaidaR11EndpointsTests.cs`): novembro de 2026 vivido num relógio próprio pelas rotas reais, conferido contra um caderno à parte. As quantidades fecham o custo médio em centavos inteiros; mude-as juntas, senão o caderno e o sistema divergem por arredondamento. Menu com as áreas desligadas: `frontend/app/src/shell/abas.test.ts`.
