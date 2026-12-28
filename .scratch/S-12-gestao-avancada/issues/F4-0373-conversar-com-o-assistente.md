# F4-0373: Conversar: dúvidas do sistema e ir para a tela

**What to build:** Painel lateral na web e tela cheia em Mais no celular. A pessoa pergunta "como fecho o caixa?" ou diz "me leve ao DRE" e recebe a resposta aos poucos, com o botão que abre a tela. Pode parar, continuar depois, rever e apagar conversas. Sem chave, só quem pode configurar vê o convite. Histórias 65, 67, 71 a 75, 84, 85, 98.

**Blocked by:** F4-0372

**Touches:** backend/src/Assistente/**, backend/src/Api/**, frontend/packages/api-client (rota SSE), backend/migrations, frontend/app/src/features/assistente/**, registro de telas (exportação), docs/guias (empacotados)

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 1000..1009

**Status:** ready-for-agent

- [ ] Só oferece telas que a pessoa pode abrir; o registro de telas tem uma fonte só, com a cópia conferida no CI
- [ ] Resposta mostrada como texto simples: HTML, imagem e link externo não são interpretados
- [ ] Parar, queda do provedor e recarregar no meio deixam a conversa marcada, sem travar
- [ ] Conversa de outra pessoa, unidade ou organização é negada, também para o dono; vencidas são apagadas no prazo
- [ ] No salão do celular não há botão flutuante
- [ ] Carregado sob demanda; axe limpo; imagens para o dono ver
