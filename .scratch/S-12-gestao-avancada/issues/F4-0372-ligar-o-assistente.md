# F4-0372: Ligar o assistente com a chave da casa

**What to build:** Em Configurações, o dono escolhe a Anthropic, cola a chave, testa, escolhe o modelo da lista que o provedor devolve e aceita o aviso de que dados serão enviados. Pode trocar, remover, usar outra chave numa unidade ou deixar a unidade sem IA. Nasce o módulo do assistente e o provedor simulado dos testes. Histórias 76 a 80, 97, 99, 101.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Assistente/** (novo), backend/modules.dependencies.json, backend/src/Kernel/Audit (SensitiveData), backend/src/Permissoes/**, backend/src/Plataforma/** (área), backend/src/Api/**, frontend/packages/api-client, backend/migrations, frontend/app/src/features/assistente/** (novo), docs/agents/

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0990..0999

**Status:** ready-for-agent

- [ ] A chave cifrada nunca volta: só os quatro últimos caracteres; não aparece em resposta, log, auditoria nem erro
- [ ] Sem `ASSISTENTE_MASTER_KEY`, a tela diz que o recurso não está disponível e o servidor sobe normalmente
- [ ] Endereço do provedor fixo no código; adaptador escrito com a documentação atual aberta
- [ ] Chave inválida, sem crédito e provedor fora do ar viram mensagens simples
- [ ] Trocar de provedor pede novo aceite, auditado com a versão do texto
- [ ] Suporte entrando como cliente não vê nem muda nada; permitido, negado, outra organização
- [ ] ADR-043; nenhum teste do CI chama provedor real
