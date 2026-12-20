# F4-0263: API atrás do proxy: HSTS e endereço do cliente

**What to build:** Atrás do proxy TLS (Railway hoje, qualquer host depois), a API reconhece que a conexão do navegador é HTTPS e conhece o endereço real do cliente também quando a chamada passa pelo Caddy do front. Achados do F4-0258.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Api/**, frontend/app/Caddyfile, Dockerfile.front, backend/tests/**, docs/runbooks/**, docs/agents/contexto-e-rota.md

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP e os contêineres do ensaio)

**Status:** em andamento (código integrado em `dev-v2`; falta a conferência em staging, com o dono: a faixa do proxy do Railway não é garantida por ele)

- [ ] HSTS sai atrás do proxy TLS e nunca em HTTP puro (hoje só `X-Forwarded-For` é lido; medido no F4-0258)
- [ ] Dois clientes pelo front são contados em separado pela proteção de login; hoje a API provavelmente vê um endereço só (deduzido, não medido)
- [ ] Cliente não consegue forjar o próprio endereço por cabeçalho, nem direto na API nem pelo front
- [ ] Imagens base de `Dockerfile.front` fixadas por digest
- [ ] Conferência em staging descrita no runbook e feita só com o dono
