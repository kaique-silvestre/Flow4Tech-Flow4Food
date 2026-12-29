# F4-0384: Banco do staging dorme sem uso e acorda no primeiro acesso

**What to build:** o PostgreSQL do `staging` fica desligado e só liga quando alguém usa o sistema de testes (pedido do dono, 2026-12-29). O Railway já faz isso (Serverless) para um serviço sem tráfego de saída, mas as rotinas de segundo plano da API consultam o banco a cada segundo. Com `Flow4Tech:Banco:RepousoMinutos` ligado, a API deixa o banco em paz depois desse tempo sem requisição, e a primeira requisição seguinte espera o banco acordar. O padrão é 0: produção não muda.

**Blocked by:** None

**Touches:** backend/src/Infrastructure/Data (Repouso, EsperaDoBanco), as rotinas de segundo plano, backend/src/Api, backend/src/Infrastructure/Migrator, docs/runbooks/deploy.md, docs/agents/project.md

**Nature:** objective

**tdd-scope:** a regra de repouso e a espera pelo banco (puras); o host de verdade não abre conexão antes da primeira requisição

**Status:** done

- [x] Sem requisição por 5 minutos (e do início do host até a primeira), nenhuma rotina abre conexão; `/health/*` e endereço desconhecido não contam como uso
- [x] Requisição longa (tela ao vivo) mantém acordado; o prazo conta do fim dela
- [x] A primeira requisição depois do repouso espera o banco (até 30 s); as que chegam juntas esperam o mesmo despertar
- [x] O migrator do deploy espera o banco acordar (até 60 s)
- [x] Sem a variável, nada muda
