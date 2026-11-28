# F4-0148: G4 tela: clientes at /gestao/clientes

**What to build:** block G of slice S-05 (see the spec, Solução e Decisões de implementação). Ticket de tela: só tela, sobre o backend já mergeado.
**Blocked by: F4-0147**
**Touches:** frontend/app/src/**, frontend/app/e2e/**
**Nature:** ui
**tdd-scope:** required
**Status:** done

Referência: protótipo `index.html#m=web&screen=clientes` (adaptado a tablet e celular), ADR-017, spec histórias 16 e 17, critérios 2, 4 e 8. Abas Fiado e vouchers ficam para o F4-0150; mesclar duplicados, etiquetas, nascimento, histórico e exportação não têm backend e ficam fora.

## Critérios de aceite
- [x] `/gestao/clientes` exige `cliente:ver`; sem ela (ou 403) mostra "Você não tem permissão para isso." e a aba "Clientes" não aparece (aba de mesa: tablet e computador).
- [x] A lista mostra nome, contato e situação; busca por nome ou telefone no servidor; estados esqueleto, vazio, busca sem resultado, erro com "Tentar novamente" e aviso do limite de 50. Tabela no tablet e computador, cartões no celular.
- [x] Sem `cliente:ver-dados-pessoais` os contatos aparecem como o servidor mascara, com aviso em palavras, e o cadastro não é editável por quem os vê mascarados.
- [x] "Novo cliente" (só com `cliente:cadastrar`) não envia sem o consentimento marcado (desmarcado por padrão); envia finalidade e versão do texto; erros do servidor em palavras e nada digitado se perde.
- [x] Duplicidade (409) mostra os candidatos como vieram, oferece abrir o cadastro ou "mesmo assim"; mudar um campo desfaz a confirmação. Vale no cadastro e na edição.
- [x] Editar (`cliente:editar`, ativo, consentimento vigente) salva nome e contatos.
- [x] Retirar consentimento (`cliente:editar`) e anonimizar (`cliente:anonimizar`) pedem confirmação, atualizam a ficha e, depois, não permitem edição nem vínculo novo.
- [x] Vínculo opcional (`cliente:vincular` e `comanda:ver`): vincular, substituir e desvincular uma comanda aberta com a versão dela; conflito de versão avisa e recarrega; cliente retirado ou anonimizado só pode ser desvinculado.
- [x] Toda rota usada já declara RequireSession e RequirePermission e é auditada no backend (F4-0147); a tela não cria rota.

## Closeout
files: frontend/app/src/features/clientes/ (ClientesPage, ClienteSheet, NovoClienteSheet, ComandasDoCliente, FormularioDoCliente, consultas, logica, clientes.css), src/router.tsx, e2e/clientes.spec.ts
tests: clientes/logica.test.ts, clientes/ClientesPage.test.tsx; app 744 passed (49 files), design-system 115, api-client 1
proved: rules via unit; list, masking, consent, duplicate, edit, revoke, anonymize, link, permissions via component
shots: pending (screenshots and design review are a later step); e2e/clientes.spec.ts written, NOT run
console: not checked (app not started)
states built: loading, empty, no result, error, no permission, masked, duplicate, not found, revoked, anonymized
refs applied: prototype #m=web&screen=clientes: header and "Novo cliente", search, customer/contact/status table, record with Cadastro and Privacidade
deviations from DESIGN.md: none in tokens; record and form are side panel/bottom sheet; reuses agenda.css and central.css classes (CSS budget)
not covered: vite.config.ts apiPaths lacks `clientes` (outside Touches, dev/preview do not proxy it); axe and visual check; merge, tags, birth date, history, export
lint/typecheck: clean (biome, tsc, arch:front, dead:front); bundle: entry 139.5/141, total 233.8/240, CSS 9.3/9.5 kB
