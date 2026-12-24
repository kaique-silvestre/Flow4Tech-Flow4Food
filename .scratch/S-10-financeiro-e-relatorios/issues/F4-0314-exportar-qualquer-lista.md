# F4-0314: Exportação de qualquer lista em CSV e Excel

**What to build:** Escritor XLSX mínimo próprio (uma planilha, texto e número, sem fórmula); neutralização de fórmulas única para CSV e XLSX; rota de exportação por lista com os mesmos filtros da tela, `exportacao:executar` auditada; volume acima do limiar dispara aviso crítico ao dono. História 74 e 75.

**Blocked by:** F4-0305

**Touches:** backend/src/Infrastructure/** ou Relatorios/Domain (escritor XLSX mínimo, neutralização compartilhada), backend/src/Api/** (rota genérica por lista), frontend/app/src/** (botão Exportar nas listas)

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Arquivo XLSX abre (validado por leitura com o leitor existente) e CSV com BOM e `;`
- [ ] Célula iniciada por `= + - @` tab CR sai neutralizada (FsCheck)
- [ ] Exportação respeita filtros e permissão da lista; auditada; aviso de volume incomum
- [ ] Nenhum pacote novo sem ADR
