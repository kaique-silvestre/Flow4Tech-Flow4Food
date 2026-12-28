# F4-0364: Comparar eventos e saber quanto precisa vender

**What to build:** O resultado passa a comparar com os mesmos dias da semana sem evento e a dizer quanto o evento trouxe a mais. Antes do evento, mostra quanto é preciso vender para empatar. Relatórios ganha o ranking por tipo e por atração. Histórias 35, 36, 37.

**Blocked by:** F4-0363

**Touches:** backend/src/Relatorios/**, backend/src/Api/**, frontend/packages/api-client, frontend/app/src/features/agenda/**, frontend/app/src/features/relatorios/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0910..0919

**Status:** ready-for-agent

- [ ] Média das últimas quatro datas comparáveis, com a casa aberta; menos de duas: diz que não há base
- [ ] Sem margem conhecida, o ponto de empate não é mostrado
- [ ] Ranking marca eventos sobrepostos e exporta em CSV
- [ ] Permitido, negado, outra organização; axe limpo
