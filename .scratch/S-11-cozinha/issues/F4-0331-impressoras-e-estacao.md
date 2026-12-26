# F4-0331: Impressoras, fila de impressão e estação no navegador

**What to build:** Cadastro de impressoras por unidade (nome, 58 ou 80 mm, praças, ativa) com `impressora:gerenciar` [A] auditada; trabalhos de impressão gerados ao nascer o pedido (automática) ou sob pedido (manual), com texto de largura fixa por regra pura; estação de impressão no navegador (`/gestao/cozinha/estacao`) que assina os trabalhos da unidade, imprime e confirma por id; trabalho não confirmado no prazo vira alerta na tela e Ação `cozinha.impressao-falhou` ao gerente; porta `IImpressoraDePreparo` para adaptadores futuros (decisão 4). Emenda o ADR da cozinha. Histórias 12, 65 a 72, 78.

**Blocked by:** F4-0325

**Touches:** backend/src/Cozinha/** (impressoras, trabalhos, texto do papel, porta), backend/src/Api/** (rotas e fluxo da estação), backend/migrations (nova), backend/src/Permissoes/**, backend/src/Notificacoes/Domain/** (tipo novo), docs/adr (emenda), frontend/app/src/features/cozinha/** (estação, impressoras em configurações), frontend/packages/api-client

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0780..0789

**Status:** ready-for-agent

- [ ] Texto do papel por regra pura (FsCheck: nenhuma linha passa de 32/48 colunas, nenhum item omitido)
- [ ] Estação reconectando não duplica trabalho; confirmar duas vezes não reimprime
- [ ] Estação só recebe trabalhos da sua unidade e organização
- [ ] Permitido, negado, outra organização; RLS nas tabelas novas
