# F4-0156: G9 tela: edicao da matriz perfil x permissao at /gestao/perfis

**What to build:** block G of slice S-05 (see the spec, Solução e Decisões de implementação). Ticket de tela: só tela, sobre o backend já mergeado.
**Blocked by: F4-0155**
**Touches:** frontend/app/src/**, frontend/app/e2e/**
**Nature:** ui
**tdd-scope:** required
**Status:** done

Spec: história 22, UI Contract "Usuários e perfis" (estado sem permissão, fluxo editar matriz), critérios 2, 4 e 12. Referência: protótipo `#m=web&screen=perfis` e `&view=matriz`.

- [x] `/gestao/perfis` lê `GET /perfis/matriz` e mostra duas vistas: "Por perfil" (edição) e "Matriz comparativa" (`?view=matriz`, só leitura, o nome do perfil no topo da coluna abre o detalhe dele).
- [x] A matriz tem uma linha por permissão do catálogo (agrupada, com nome em português e o código; permissão desconhecida aparece pelo código) e uma coluna por perfil; concedida, restrita, bloqueada e não concede se distinguem por símbolo e texto, não só por cor; a busca filtra as linhas.
- [x] Dono altera as permissões de um perfil editável (conceder, retirar, limites) e salva com `PUT /perfis/{perfil}/regras`; regras não tocadas (inclusive por unidade e bloqueios) voltam iguais; a barra mostra a contagem, com Salvar e Descartar.
- [x] Limite só aparece onde o servidor mede o valor: percentual em `comanda:desconto` e `cardapio:preco-alterar`; valor e teto diário também em cortesia, brinde, estorno, sangria, suprimento e aprovar diferença; percentual fora de 0 a 100 é recusado na tela.
- [x] Perfil padrão (`editavel` falso) é só leitura; sem `perfil:gerir` a tela é só consulta; perfil que acompanha um modelo trava o que vem do modelo. Nenhuma decisão olha o nome do perfil.
- [x] Sem `perfil:ver` (ou 403 na leitura) mostra "Você não tem permissão para isso."; carregando em esqueleto; erro com "Tentar novamente"; sem perfil editável oferece os modelos a quem pode gerir.
- [x] Recusas da gravação (403 sem motivo, 404, 409 `perfil-de-fabrica`, 400, sem conexão) aparecem em palavras e mantêm as alterações para tentar de novo.
- [x] Acesso: aba "Perfis" para quem tem `perfil:ver` (fora do celular) e atalho na tela Pessoas (todas as faixas); `vercel.json` já reescreve `/perfis` para a API.
- [ ] Critério 4: controles nativos com nome acessível, alvo de 44 px e foco visível (nomes e alvos feitos; axe e conferência visual nas quatro larguras pendentes).

Fora deste ticket: backend, criar/duplicar/renomear/excluir perfil (sem rota), motivo da mudança (a API não aceita), capturas e revisão de design, e2e.
