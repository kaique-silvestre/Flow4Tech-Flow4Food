# F4-0178: Visual parity 1.3: web and phone shell

**Status:** done
**Blocked by:** F4-0177

Package 1.3 of `.scratch/S-05-gestao-web-e-telas/visual-F4-0175/plano.md`: files, deliverables, e2e specs and acceptance captures are listed there.

## Entregue
- Menu lateral 264/200/72 sobre o fundo da página, com organização e troca de unidade, grupos, contagem de comandas abertas com ponto das paradas e a pessoa com Sair; trilho no tablet.
- Barra de 59px (recolher, data e caixa aberto desde, tema), migalhas e um título por rota (`staticData`); o `h1` "Salão" saiu.
- Celular: cabeçalho por tela com a unidade clicável, abas Comandas, Mesas, Caixa e Mais (`features/mais`: Cardápio, Usuários, Sair), comanda aberta em tela cheia, coluna flex para a barra fixa ficar no pé, `calc()` de 56px removidos.
- Um só aviso âmbar de sem conexão, que vira o botão da fila.
- Parâmetros de aba de caixa e cardápio declarados no `router.tsx`.
- Sem sino, sem busca (3.6) e sem papel da pessoa (não vem da API).

## Prova
- Casca (`c41cfe8`): lint, typecheck, `test:coverage` (1070 do app e 209 do design system), `arch:front`, `dead:front` e orçamento (entrada 148971 B, total 276199 B, CSS 14330 B). Navegador: specs simulados nas quatro resoluções (1354 passaram; 9 falhas corrigidas ou causadas pela máquina dormir, rodadas de novo com sucesso) e specs de API real em 390 e 360 sobre stacks novas, acessibilidade incluída.
- Correções de revisão (`0ac9dc0`): o spec novo da barra de rodada falhava antes (58px abaixo da janela) e passa em 1440x900, 1280x720 e 820x1180, com e sem conexão; `test:coverage` (1072 e 212), demais gates e orçamento (entrada 149172 B, total 276354 B, CSS 14488 B); suíte de navegador inteira sobre stack nova (1557 passaram, 1401 puladas por projeto).
- Sobras da revisão, fechadas no commit do F4-0177: ordem do DOM do cabeçalho do celular com asserção de Tab em reservas a 390, um `h1` na comanda aberta (carregando e erro incluídos), aviso de sem conexão com título e segunda linha, espaço da barra de status na comanda em tela cheia e ícones de 16px apagados na barra superior.

## Review fixes (wave 1)

Round bar of the comanda panel on the screen before any scroll (online and offline); phone header order (title, unit line, subtitle and buttons); solid action bar on the phone comanda; own marker for a reserved table; save bar of the profiles above the phone tabs; ink frame on a pressed chip from 500px.
