# F4-0164: clientes visual review fixes

**What to build:** corrigir os bloqueios da revisão visual de `/gestao/clientes` (F4-0148), seguindo o protótipo `#m=web&screen=clientes` (decisão do dono em 2026-11-28: janela central, não painel lateral).
**Blocked by:** F4-0148
**Touches:** frontend/app/src/features/clientes/**, frontend/design-system/src/**, frontend/app/e2e/clientes.spec.ts
**Nature:** ui
**tdd-scope:** required
**Status:** done

## Critérios de aceite
- [x] Telefone, CPF e CNPJ aparecem formatados; valores mascarados aparecem como o servidor mandou.
- [x] No computador, ficha e "Novo cliente" são janela central; a ficha tem abas (Cadastro, Comandas, Privacidade) e o cadastro usa duas colunas.
- [x] Trocar de aba não perde o que foi digitado.
- [x] O rodapé das folhas fica preso embaixo no painel lateral.
- [x] Anonimizar e retirar consentimento abrem confirmação com o nome; anonimizar usa botão de perigo; "Voltar" devolve o foco.
- [x] O aviso de duplicidade e "Abrir cadastro" ficam visíveis.
- [x] No celular o nome não é cortado; na tabela a linha inteira abre a ficha e mostra que abre.
- [x] Capturas dos estados que faltavam, em 1440, 820, 390 e 360, claro e escuro, com axe.

## Fora do escopo
Observações não bloqueantes da revisão (cartão da tabela e avatar, peso do título, hierarquia do consentimento, alinhamento dos botões de comanda, aba ativa no celular).

## Closeout
shots: 160 geradas por e2e/clientes.spec.ts (96 testes, axe); versionado um recorte em shots/F4-0148
review: design-reviewer PASS na quarta rodada
not covered: as outras folhas do app ganharam o novo rodape (flex) sem revisao visual propria
