# F4-0297: Plano de contas em dois níveis e rateio por unidade (prefactor)

**What to build:** Substitui `categorias_despesa` por `plano_contas` (receita|despesa, grupo do DRE fixo em código, categoria editável) sem apagar a tabela antiga: a migração copia cada categoria para o grupo correspondente mantendo o id, e cria o plano padrão da decisão 1 na primeira leitura. Categoria usada só desativa. Conta a pagar da organização pode ser rateada entre unidades por percentual (soma exata em centavos, resto às primeiras). O DRE atual continua dando os mesmos números. Histórias 23 a 27.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Financeiro/**, backend/src/Relatorios/Application/** (DRE lê o plano), backend/src/Api/FinanceiroEndpoints*, backend/migrations (nova), frontend/app/src/features/financeiro/** (aba `cat`)

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Contas e DRE anteriores à migração dão os mesmos totais (teste antes/depois com dados conhecidos)
- [ ] Plano padrão da decisão 1 nasce na primeira leitura; renomear, criar, mover e desativar auditados
- [ ] Categoria com conta não é apagada (409) e desativada some das escolhas, não do histórico
- [ ] Rateio: FsCheck prova soma exata; percentuais fora de 100 recusados
- [ ] Rotas com permissão (`financeiro:categoria-gerenciar`), negado e outra organização; contrato regenerado
