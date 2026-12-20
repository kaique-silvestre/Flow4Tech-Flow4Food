# F4-0255: Extrator do legado e conferência

**What to build:** Console descartável que lê cópia do banco antigo em modo leitura, filtra o tenant 4, anonimiza quando pedido e gera planilhas, pendências e correspondência de identificadores; e a conferência antigo x novo. Histórias 1, 2, 4 a 6 e 9 a 14.

**Blocked by:** F4-0253, F4-0254

**Touches:** backend/tools/**, backend/tests/**, docs/runbooks/migracao.md

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada ou linha de comando contra PostgreSQL real; regras puras em unitário)

**Status:** done (provado com banco sintético; a carga real espera a exportação e a decisão sobre a taxa de serviço)

- [x] Banco antigo sintético, extrator, importadores e conferência fecham com diferença zero, duas vezes, sem duplicar
- [x] Divergência plantada aparece com a causa
- [x] Nenhuma escrita no banco antigo; outros tenants nunca saem
- [x] Saída anonimizada não contém nome, telefone, e-mail nem documento reais
