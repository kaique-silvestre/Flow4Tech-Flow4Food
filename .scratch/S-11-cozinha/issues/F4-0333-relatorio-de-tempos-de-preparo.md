# F4-0333: Relatório de tempos de preparo

**What to build:** Contrato `IConsultaDeTemposDePreparo` em `Cozinha` e aresta `Relatorios -> Cozinha`; relatório por praça, produto e faixa horária (até 92 dias): espera, preparo e entrega, média e p90, % no alvo; CSV pelo exportador existente; permissão `relatorio:ver-cozinha` (dono, gerente). Aba nova em Relatórios. Histórias 73 a 76.

**Blocked by:** F4-0326

**Touches:** backend/src/Cozinha/Application/** (contrato), backend/src/Relatorios/**, backend/modules.dependencies.json, backend/src/Api/**, backend/src/Permissoes/**, frontend/app/src/features/relatorios/**, frontend/packages/api-client

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0800..0809

**Status:** done

- [x] Estatística por regra pura (FsCheck contra um cálculo de referência; % no alvo entre 0 e 100)
- [x] Permitido, negado, outra organização; período acima de 92 dias recusado
- [x] CSV com neutralização de fórmulas

**Fechamento:**
- "% no alvo" conta pedidos (história 74) no total, por praça e por horário; por produto conta itens. O pedido só é julgado quando todos os itens estão prontos.
- Cada pedido é medido pelo tempo-alvo que valia quando foi enviado: mudar o alvo não reescreve o passado. Se mudou no período, a tela mostra a faixa.
- Itens cancelados e recusados ficam fora. Itens que ninguém marcou como prontos ficam fora dos tempos e a tela diz quantos são.
- Nas etapas curtas não existe "começar", então "Até começar" aparece como "—".
- A aba tem período próprio, com a opção de 90 dias. Migração 0800: só o índice por data de envio.
- O F4-0334 (arquivamento) precisa considerar que este relatório lê `itens_de_preparo`: mês arquivado sai do relatório.
