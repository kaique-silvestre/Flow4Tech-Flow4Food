# Handoff S-09 (Fase 6: Control Tower e cobrança), 2026-12-21

Leia antes: `CLAUDE.md`, esta pasta (`spec.md`, `issues/`, `packets/` com closeouts), `docs/agents/plataforma.md`.

## Onde está o trabalho
- NÃO usar o checkout principal `/Users/kaique/Projetos/pessoal/Flow4Tech-Flow4Food` (dev-v2 da Fase 5, outro chat), nem `.claude/worktrees/*`, nem containers `flow4tech-flow4food-*` e `f4preview-*`. Sem push.
- Branch da fase: `docs/F4-0274-spec-control-tower`, worktree `/Users/kaique/Projetos/pessoal/Flow4Tech-S09`, HEAD 3c51720a (+ este arquivo). Contém 12 de 15: F4-0275..F4-0285 e F4-0288, todos `done`.
- Worktrees por ticket: `/Users/kaique/Projetos/pessoal/Flow4Tech-S09-<NNNN>` (branch `feat/F4-NNNN-...`). Integração: o agente do ticket faz `git merge docs/F4-0274-spec-control-tower` na branch dele, resolve, regenera contrato; depois `git merge` (fast-forward) na branch da fase.

## Pendente, em ordem
1. `Flow4Tech-S09-0286` (branch `feat/F4-0286-ciclo-da-assinatura`): ticket commitado (41a7aadb). MERGE da branch da fase INTERROMPIDO no meio (MERGE_HEAD presente). Terminar: juntar o filtro de impersonação (F4-0288) com o de assinatura no `RequestContext`/sessão do app (impersonação vale em qualquer estado; leitura continua recusando escrita; exportação segue negada na impersonação); testar impersonar organização suspensa e bloqueada; regenerar `openapi.json`, `schema.ts`, `audit.catalog.txt`, `permissions.catalog.txt`; bundle do control. Se preferir, `git merge --abort` e refazer.
2. `Flow4Tech-S09-0288`: edição NÃO commitada consertando 2 falhas que o teste de isolamento acusa: (a) chave única de `plataforma_funcionalidades_nivel` sem `organizacao_id` (F4-0283; migração nova 0396, não editar 0385); (b) `planoId` de `controlTrocarPlanoDaOrganizacao` não mapeado em `Recursos` de `IsolamentoPorContrato.cs` (F4-0285; os motivos citam uma classe `OrganizacoesDoControlPlanosEndpointsTests` que não existe). Revisar, rodar Isolation e o contrato, commitar `fix(plataforma): F4-0283 ...` / `F4-0285 ...`, integrar.
3. F4-0287 Cobrança (decisão: manual, porta para provedor depois): registrar pagamento (renova período pago, tira do atraso), ajuste até o limite [L], tela Cobrança (MRR, atrasos, vencimentos), receita no cockpit; MAIS a coluna por plano da matriz de funcionalidades (ficou de fora do 0283 e do 0285; usar `IPlanoDaOrganizacao`). Rotas `/control/api/cobranca...`, migração 0410.
4. F4-0289 Fechamento: rodar a suíte completa DE DIA (`IsolamentoPorContratoEndpointsTests` falha à noite por horário em sementes antigas do salão, nada da Control Tower), critério de saída de R9 por teste nomeado, revisão visual única (design-reviewer) com screenshots, e2e/axe do control, job de bundle/CI do control (`docs/agents/ci-gates.md` ainda diz que o control não tem build), revisar o orçamento do control (subiu a cada tela: JS total 184 kB), merge no dev-v2 (renumerar IDs/migrações se a Fase 5 usou os mesmos), CI verde, fechar a fatia em `docs/tickets.md`.

## Regras aceitas pelo dono
- Por ticket só testes da área; suíte completa e CI no fechamento. Sem screenshots por ticket. No máximo 3 agentes em paralelo. Nomes de rotas, menu e número de migração fixados antes de cada leva.
- Rotas de dados da Control Tower sob `/control/api/*` (sessão do F4-0275 em `/control/login|renovar|sair|trocar-senha|eu`).
- Processo web nunca recebe a credencial do operador; a plataforma usa `flow4tech_plataforma` com funções `SECURITY DEFINER` estreitas. Atos em organização: trilha da plataforma `tentar` confirmada antes, depois o ato, `falhar-ato` se falhar.
- Decisões do dono (2026-12-20): plano único Piloto sem preço/limite; tabela de estados de F12 com os padrões propostos; impersonação super livre + Suporte só leitura 30 min com motivo nas organizações atribuídas; cobrança manual.

## Em aberto para o dono
- Lista de IP da Control Tower não filtra pessoas: front e app chegam à API por rewrite da Vercel, a API vê o IP da Vercel. Opções: proxy próprio que escreva `X-Forwarded-For` (como o Caddy do F4-0263) ou control chamando a API direto (exige CORS e cookie entre sítios).
- Retenção de dados padrão 12 meses (valor do protótipo; spec não define).
- Organização criada depois nasce sem plano (1 unidade, usuários sem limite) até alguém escolher o plano.
