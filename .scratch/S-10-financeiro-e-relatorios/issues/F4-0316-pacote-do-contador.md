# F4-0316: Pacote do contador mensal

**What to build:** Job gera ZIP por mês e unidades escolhidas (decisão 4): CSVs de vendas por dia e método, recebimentos e repasses, contas pagas, contas abertas a pagar e a receber, extratos, DRE (regime escrito) e CMV; XMLs de NF-e; LEIAME; índice com SHA-256. Guardado na camada fria com expiração de 7 dias; aviso quando pronto; download autenticado e auditado (`financeiro:exportar`). Histórias 55 a 59.

**Blocked by:** F4-0303, F4-0304, F4-0314, F4-0315

**Touches:** backend/src/Financeiro/** ou Relatorios (job do pacote), backend/src/Compras/Application/** (XMLs por contrato), backend/src/Api/**, frontend/app/src/features/financeiro/**

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Mês conhecido: lista de arquivos, totais de cada CSV iguais aos relatórios do período, XMLs e hashes do índice conferidos
- [ ] Escolher unidades limita o conteúdo
- [ ] Link expira; download auditado; outra organização recusada
- [ ] Acento e centavos certos ao abrir como CSV brasileiro
