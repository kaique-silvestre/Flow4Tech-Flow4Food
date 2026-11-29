# F4-0163: Caddyfile proxies every API prefix

**What to build:** o `frontend/app/Caddyfile` não encaminhava `/agenda`, `/clientes`, `/reservas` e `/promocoes` para a API: no deploy via Caddy essas chamadas recebiam o `index.html`. Incluir os quatro prefixos e guardar o arquivo com o mesmo teste do `vercel.json`, contra o `openapi.json`.
**Blocked by:** nenhum
**Touches:** frontend/app/Caddyfile, frontend/app/src/vercel.test.ts
**Nature:** objective
**tdd-scope:** required
**Status:** done

- [x] Teste falha para os quatro prefixos antes da correção.
- [x] Todo prefixo do openapi.json (o caminho e subcaminhos) casa com o matcher `@api`.
