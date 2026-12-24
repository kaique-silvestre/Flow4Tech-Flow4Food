# F4-0302: Fiado com vencimento e contas a receber avulsas

**What to build:** Fiado passa a gravar vencimento (padrão 30 dias por organização, exceção por cliente, ADR-013) em `Pagamentos`; `Financeiro` lê por contrato e mostra cada fiado como conta a receber com atraso. Conta a receber avulsa com categoria de receita e vencimento; baixa total ou parcial lança na conta. Lista por situação, origem e vencimento, com totais. Histórias 18, 19, 21 e 22.

**Blocked by:** F4-0301

**Touches:** backend/src/Pagamentos/** (vencimento do fiado, prazo em configuração), backend/src/Financeiro/** (avulsas, lista unificada, `IConsultaDeFiado`), backend/src/Api/**, backend/migrations (nova), frontend/app/src/features/financeiro/** (aba `receber`)

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Fiado novo nasce com vencimento; fiado antigo aparece com o vencimento calculado da data da compra
- [ ] Avulsa: criar, baixar parcial, cancelar com motivo; auditado
- [ ] Lista e totais conferidos em centavos com dados conhecidos
- [ ] Permitido, negado, outra organização
