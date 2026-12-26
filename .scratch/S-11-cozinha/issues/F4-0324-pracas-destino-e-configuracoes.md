# F4-0324: Praças, destino do produto e configurações da cozinha

**What to build:** Praças por organização com ativação e praça padrão por unidade; destino produto → praça ou "não passa pela praça" e praça padrão por categoria, resolvido por regra pura (produto > categoria e pai > padrão da unidade). Configurações em camadas `cozinha.fila-de-preparo`, `cozinha.tempo-alvo-minutos`, `cozinha.etapas`, `cozinha.impressao`, `cozinha.confirmacao-impressao-segundos` (decisão 7). `cozinha:configurar-pracas` [A] auditada. Front: Configurações › Cozinha e bar (praças e opções), campo "Sai em qual praça" no produto e praça padrão na categoria. Histórias 1 a 14.

**Blocked by:** F4-0323

**Touches:** backend/src/Cozinha/** (praças, destinos, settings), backend/src/Api/**, backend/migrations (nova), backend/src/Permissoes/** (catálogo e perfis modelo), frontend/app/src/features/cardapio/** (campo praça), configurações da unidade no front, frontend/packages/api-client

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0710..0719

**Status:** ready-for-agent

- [ ] Resolução da praça por regra pura (FsCheck: todo produto resolve para uma praça ativa da unidade ou para "não passa")
- [ ] Rotas de praça e destino: permitido, negado, outra organização; RLS nas tabelas novas
- [ ] Opções aparecem nas configurações em camadas com trava e histórico
- [ ] Permissão nova nos catálogos, rótulos, perfis modelo, `PermissoesDoUsuarioEndpoints` e expressão de `PagamentosEndpointsTests`
- [ ] Prefixo `/cozinha` no proxy (Vite, Vercel, dois Caddyfiles) e rotas no `IsolamentoPorContrato`
