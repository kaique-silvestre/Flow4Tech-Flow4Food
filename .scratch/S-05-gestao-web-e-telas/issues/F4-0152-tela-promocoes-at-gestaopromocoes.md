# F4-0152: G6 tela: promocoes at /gestao/promocoes

**What to build:** block G of slice S-05 (see the spec, Solução e Decisões de implementação). Ticket de tela: só tela, sobre o backend já mergeado.
**Blocked by: F4-0151**
**Touches:** frontend/app/src/**, frontend/app/e2e/**
**Nature:** ui
**tdd-scope:** required
**Status:** done

- [ ] Critérios: ver o item correspondente da spec (critérios 11 a 14 e 1 a 10 conforme o G).
- [x] Toda rota nova declara RequireSession e RequirePermission, audita na mesma unidade de trabalho e tem teste de caso permitido, negado e de outra organização. (Não há rota nova.)

## Critérios concretos (spec: história 19, UI Contract "Promoções", critérios 2, 4 e 9)

Só tela, sobre `GET|POST /promocoes` e `PUT /promocoes/{id}` (F4-0151, ADR-020). Nenhuma rota nova.

- [x] C1 Acesso: `/gestao/promocoes` e o item "Promoções" no menu (tablet e computador) só com `promocao:ver`; sem ela, "Você não tem permissão para isso." (também num 403). Sem `promocao:gerenciar` a tela é só leitura, sem botão de criar, editar ou ativar.
- [x] C2 Lista: nome, produtos, tipo, oferta, quando e onde, situação em palavras (Ativa agora, Agendada, Fora da janela, Desativada, Encerrada); filtros por tipo e situação com contagem.
- [x] C3 Estados: carregando, vazio, filtro sem resultado, erro com "Tentar novamente", sem conexão.
- [x] C4 Criar: promoção (percentual ou valor por unidade, 1 a 20 produtos) e combo (produtos e quantidades, 2 ou mais unidades, preço fechado); a tela valida o formato antes de enviar e nunca envia unidade nem valor calculado.
- [x] C5 Agendar: pontual (um dia ou período) ou recorrente (dias da semana, começo e fim opcionais), horário opcional (pode atravessar a meia-noite), todas as unidades ou só a ativa.
- [x] C6 Ativar e desativar em um toque, reenviando a regra como está com a `versao` vista; instantes gravados não mudam se as datas não forem editadas.
- [x] C7 Conflito de versão (409): a lista atualiza, o formulário mantém o digitado, mostra como a regra está agora, permite carregar a versão atual; salvar de novo usa a versão nova.
- [x] C8 Conflito entre regras: regras ligadas e não encerradas que pegam o mesmo produto no mesmo momento são avisadas na lista e no formulário (aviso, não bloqueio; ADR-020).
- [x] C9 Editar: tipo e produtos não mudam (a tela diz); 404 fecha e atualiza; 400, 403 e falha de rede têm texto próprio.
- [ ] C10 Várias telas e teclado: uma interface (folha no celular, painel no tablet e computador), controles nativos com foco visível, nenhum estado só por cor. (Código pronto; falta prova no navegador: capturas, axe, design-reviewer.)

## Closeout

files: `frontend/app/src/features/promocoes/{PromocoesPage,EditorDePromocao}.tsx`, `{logica,dados}.ts`, `promocoes.css`; `router.tsx`; `vite.config.ts` (fora do Touches: uma palavra no proxy de dev, como a F4-0144)
tests: `logica.test.ts` (31), `PromocoesPage.test.tsx` (37), 68 passam
proved: C1 a C9 via unit e component (rede simulada no teste)
shots: pendente (etapa posterior); e2e Playwright e axe não rodados; design-reviewer pendente
console: não verificado em navegador
states built: carregando, vazio, filtro vazio, erro, sem permissão, só leitura, sem conexão, conflito de versão, conflito entre regras
refs applied: protótipo `#m=web&screen=promocoes` → cabeçalho, ações, filtros por tipo e situação, linhas em colunas, editor com tipo, quando, onde e produtos
deviations from DESIGN.md: nenhuma de token. Do protótipo: sem os 4 cartões de resumo (contagem nos filtros); editor na folha/painel de uma coluna; ícone de menu `dot` (não há ícone de etiqueta)
not covered: promoção aplicada na tela da comanda; datas usam o relógio do aparelho (a API não expõe o fuso da unidade)
lint/typecheck: limpos; arch, dead code e bundle (CSS 9552/9728 B, JS total 242106/245760 B) dentro dos limites
