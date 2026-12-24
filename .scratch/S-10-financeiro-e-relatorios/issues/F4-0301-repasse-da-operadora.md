# F4-0301: Métodos com taxa e prazo, recebíveis de repasse e conciliação

**What to build:** Método de pagamento ganha operadora, taxa percentual (pontos-base), taxa fixa e prazo D+N corridos ou úteis (padrões da decisão 7). Pagamento registrado por cartão ou vale gera conta a receber de repasse com bruto, taxa, líquido e previsto, congelados; estorno abate ou cancela o recebível não repassado. Baixa com valor, data e conta de destino; diferença vira lançamento de ajuste. Agrupamento por operadora e data. `conta-receber:ver`, `conta-receber:baixar` [A]. Histórias 13 a 17. ADR novo de contas a receber e repasse.

**Blocked by:** F4-0299

**Touches:** backend/src/Pagamentos/** (método: operadora, taxa, prazo), backend/src/Financeiro/** (contas_receber, baixas, regra do repasse), backend/src/Api/**, backend/migrations (nova), frontend/app/src/features/financeiro/** (aba `receber`, repasses), tela de métodos de pagamento

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Líquido e vencimento por regra pura (FsCheck: líquido + taxa = bruto; D+N úteis pula fim de semana)
- [ ] Pagamento e estorno pelo caminho real do outbox, com reentrega duplicada
- [ ] Baixa concilia: diferença vira lançamento de ajuste e saldo da conta sobe pelo recebido
- [ ] Mudar a taxa do método não altera recebível já gerado
- [ ] Permitido, negado, outra organização; RLS nas tabelas novas
