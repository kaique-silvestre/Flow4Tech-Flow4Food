# F4-0290: Botão "Exportar vendas do período" em Relatórios

**What to build:** Um botão em Relatórios que baixa os dois arquivos da exportação de vendas do período (a mesma da volta ao sistema antigo, F4-0256), com as mesmas permissões da rota. Hoje a exportação não tem tela (`docs/runbooks/virada.md`, item 5). Aprovado pelo dono em 2026-12-22.

**Blocked by:** F4-0256

**Touches:** frontend/app/**, docs/runbooks/virada.md

**Nature:** ui

**tdd-scope:** required (seam: componente de Relatórios com o cliente da API)

**Status:** ready-for-agent

- [ ] Botão em Relatórios, só para quem tem a permissão da exportação
- [ ] Baixa os dois arquivos do período escolhido
- [ ] Runbook da virada atualizado (a exportação passa a ter tela)
