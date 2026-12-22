# Control Tower completa e cobrança (Fase 6)

Fatia: S-09
Aberta: 2026-12-20
Fechada: em andamento
Tickets: F4-0274..F4-0289

Status: ready-for-agent. Itens *(proposta)* foram decididos pelo assistente e valem até o dono vetar. Quatro pontos são do dono e estão em "Decisões do dono", cada um com uma recomendação; os tickets que dependem deles ficam `blocked` até a resposta. Origem: R9 (6.1 a 6.6) de `06-roadmap.md`, F12 de `02-features.md`, D12/D14/D15 de `01-visao.md`, §4 de `02d-catalogo-permissoes.md`, S13 e S16 de `03-seguranca.md`, U16 de `05-ux-design.md` e o protótipo `prototipos/control-tower.html`.

## Problem Statement
Hoje a plataforma é operada por linha de comando: o console de operação (F4-0250, F4-0267) cria organização com dono, revoga sessões, suspende, reativa e verifica auditoria, mas exige acesso ao servidor, credencial de operador e cuidado com o terminal. Não existe tela, nem administrador além de quem tem essa credencial, nem trilha própria dos atos da plataforma. A organização só tem dois estados (ativa ou suspensa); não há teste, plano, limite, cobrança, nem aviso ao dono. Não dá para liberar uma funcionalidade só para uma casa, mandar um comunicado ou entrar na conta de um cliente para dar suporte sem pedir a senha dele. Antes do segundo cliente isso vira gargalo e risco: tudo depende de uma pessoa com acesso ao banco.

## Solution
A Control Tower em `/control`: outro login, outra identidade, outros tokens, mesma base e mesmo deploy (D14). O super admin entra de um endereço permitido, cria administradores delegados com perfis de fábrica (Suporte, Financeiro, Operações, Somente leitura) e escopo por organização. Pelas telas a plataforma cria e edita organizações, unidades e usuários delas; define planos e limites; conduz cada assinatura pelos cinco estados, com motivo, histórico e aviso ao dono; liga funcionalidades por plano ou por organização; publica comunicados com alvo e leitura; entra numa organização como um usuário dela, com política por administrador, sessão marcada e ato atribuído ao administrador real; vê o cockpit, a operação (filas e rotinas) e a auditoria da plataforma; e tem botões de emergência. O estado da assinatura é decidido no servidor a cada requisição do app; o app só mostra a tela informativa.

## User Stories
Entrada e administradores
1. Como super admin, quero entrar na Control Tower com login próprio, para que nenhuma conta de cliente sirva ali e a minha não sirva no app.
2. Como super admin, quero que a primeira conta de super admin seja criada pelo console de operação, para não existir rota pública que crie administrador.
3. Como super admin, quero que só endereços da lista permitida consigam entrar, para que uma senha vazada fora da rede não baste.
4. Como super admin, quero que cinco tentativas erradas segurem o login e que eu seja avisado de todo login de administrador, para perceber ataque cedo.
5. Como administrador, quero ver na barra de cima que estou na Control Tower, em produção, e de qual endereço, para nunca confundir com o app do cliente.
6. Como administrador, quero um menu só com o que meu perfil pode fazer, e uma tela "Seu perfil não vê esta tela" dizendo a permissão que falta quando entro por endereço, para não tropeçar em botão que não funciona.
7. Como super admin, quero criar administradores delegados com um perfil de fábrica e escopo por organização, para dividir o trabalho sem dar tudo a todos.
8. Como super admin, quero desativar um administrador e encerrar as sessões dele na hora, para cortar acesso de quem saiu.
9. Como super admin, quero que minha conta não possa ser removida nem rebaixada por outro administrador, para não perder o controle da plataforma.
10. Como super admin, quero digitar a senha de novo antes de mudar administradores e permissões, para que uma sessão esquecida aberta não baste.
11. Como administrador de suporte com escopo, quero ver só as organizações atribuídas a mim, para não ver casa que não atendo.

Auditoria da plataforma
12. Como super admin, quero que todo ato de administrador fique numa trilha imutável e encadeada, separada da auditoria das organizações, para provar quem fez o quê.
13. Como administrador, quero filtrar a auditoria por pessoa, tipo e período, paginada, para achar um ato rápido.
14. Como super admin, quero um botão "Verificar integridade" que refaz a cadeia e aponta o primeiro registro adulterado, para confiar na trilha.

Organizações, unidades e usuários
15. Como administrador, quero a lista de organizações paginada, com busca e chips por situação (em teste, ativas, em atraso, suspensas, bloqueadas, encerradas), para achar a casa certa.
16. Como administrador, quero a ficha da organização em página própria com resumo, assinatura, unidades, usuários, funcionalidades e histórico, para ver tudo de uma casa num lugar.
17. Como operações, quero criar uma organização com a primeira unidade e o dono pela tela, com a mesma garantia de não duplicar do console, para não depender do terminal.
18. Como suporte, quero editar os dados da organização (nome, documento, contato), com motivo, para corrigir cadastro.
19. Como suporte, quero criar unidades em nome da organização até o limite dela, para deixar a casa pronta.
20. Como financeiro, quero definir quantas unidades a organização pode ter (pelo plano ou limite próprio), auditado, para vender unidade extra.
21. Como dono, quero continuar criando minhas unidades até o limite e ser recusado acima dele com a razão, para saber que é limite do plano.
22. Como suporte, quero criar e editar usuários de uma organização, redefinir o acesso (credencial temporária nova) e aplicar um modelo de perfil, para resolver chamado sem entrar na conta.
23. Como suporte, quero que a proteção de conta do app continue valendo quando eu mexo nos usuários (sempre um dono, dono não rebaixado), para não quebrar a casa.
24. Como super admin, quero excluir uma organização com retenção (vira encerrada; anonimização só no fim do prazo), para atender pedido de fim de contrato.

Planos, limites e assinatura
25. Como financeiro, quero um catálogo de planos com preço mensal, limite de usuários e de unidades, para vender e cobrar.
26. Como financeiro, quero que um plano não aceite limite abaixo do que alguma organização dele já usa, para não deixar casa fora do limite sem perceber.
27. Como dono, quero ser recusado com a razão ao passar do limite de usuários ou unidades do meu plano, decidido no servidor.
28. Como financeiro, quero trocar o plano de uma organização, com motivo, para atender upgrade e downgrade.
29. Como financeiro, quero iniciar teste com N dias ou data final, prorrogar até o meu limite e converter em ativa, para conduzir a venda.
30. Como dono em teste, quero uma faixa dizendo quanto falta do teste, para não ser pego de surpresa.
31. Como financeiro, quero conceder cortesia por prazo e exceção manual até uma data, até o meu limite, para negociar sem bloquear a casa.
32. Como financeiro, quero que a assinatura ativa vencida continue liberada durante a tolerância, com aviso ao dono, e vire suspensa sozinha ao passar dela.
33. Como financeiro, quero suspender escolhendo só leitura e exportação ou bloqueio total, para dosar a pressão de cobrança.
34. Como operações, quero bloquear por segurança, abuso ou questão legal, e que só o super admin libere, para que bloqueio sério não seja desfeito por engano.
35. Como financeiro, quero cancelar (agenda o encerramento para o fim do período pago) e agendar uma mudança de estado para uma data, para não depender de lembrar.
36. Como plataforma, quero que transição inválida seja recusada no servidor, sempre, para o estado nunca ficar incoerente.
37. Como dono, quero ser avisado de toda mudança na assinatura, com o motivo, para não ser surpreendido.
38. Como dono com a casa suspensa em só leitura, quero ver e exportar meus dados, sem lançar nada, e uma tela que diga o motivo e como regularizar.
39. Como pessoa de uma casa bloqueada ou encerrada fora da janela, quero uma tela neutra, sem nenhum dado.
40. Como dono de uma casa encerrada, quero exportar meus dados durante a janela de leitura, para cumprir a LGPD.
41. Como administrador, quero o histórico da assinatura com autor, horário, motivo e estado anterior e novo.
42. Como super admin, quero definir os padrões (duração do teste, tolerância, o que acontece ao fim do teste, janela de leitura, retenção), sobrescrevíveis por organização.

Cobrança
43. Como financeiro, quero registrar um pagamento (valor, data, referência), que renova o período pago e tira do atraso, para cobrar por Pix ou boleto fora do sistema.
44. Como financeiro, quero ver a receita mensal recorrente, quem está em atraso (com a tolerância restante) e os próximos vencimentos, para cobrar no dia.
45. Como financeiro, quero ajustar o valor de uma cobrança até o meu limite percentual, com motivo, para dar desconto pontual.

Funcionalidades e comunicados
46. Como operações, quero uma matriz funcionalidade × plano com chave e exceção por organização ou unidade, mostrando quantas organizações mudam antes de confirmar, para liberar aos poucos.
47. Como pessoa do app, quero que funcionalidade desligada some do menu e que a rota dela seja recusada no servidor, para não haver porta escondida.
48. Como operações, quero publicar comunicados para todas ou para organizações escolhidas, com expiração, para avisar manutenção e novidade.
49. Como pessoa do app, quero ver o comunicado uma vez, marcar como lido e não vê-lo depois de expirado.
50. Como operações, quero acompanhar quem leu cada comunicado, para saber se o aviso chegou.

Impersonação
51. Como suporte, quero entrar numa organização como um usuário dela, escolhendo modo, duração e motivo dentro da minha política, para ver o que o cliente vê.
52. Como super admin, quero definir por administrador a política de impersonação (só leitura ou escrita, tempo máximo, motivo obrigatório, organizações), para dar o mínimo necessário.
53. Como super admin, quero impersonar sem motivo nem limite de tempo, como define D15.
54. Como dono, quero ver na auditoria da minha organização que um administrador da plataforma entrou, quando e como quem, para confiar no suporte.
55. Como plataforma, quero que todo ato durante a impersonação seja atribuído ao administrador real (e ao usuário imitado como contexto), nunca só ao usuário, para não haver repúdio.
56. Como suporte, quero uma faixa fixa em todas as telas do app com quem, onde, modo, tempo restante e Encerrar, para nunca esquecer que estou dentro.
57. Como plataforma, quero que impersonação só leitura recuse toda escrita no servidor e que a sessão acabe sozinha no limite, sem depender do front.
58. Como plataforma, quero que impersonar não dê acesso a segredo (hash, certificado, chaves), nem ao super admin.
59. Como plataforma, quero que impersonação funcione em qualquer estado da assinatura, auditada, para dar suporte justamente à casa bloqueada.

Cockpit, configurações, operação e emergência
60. Como administrador, quero uma visão geral com organizações ativas, em teste acabando em 3 dias, receita com atraso, comandas de hoje, gráfico de 14 dias e lista "Precisa de atenção", para começar o dia.
61. Como administrador, quero a tabela de uso por organização (comandas, faturamento, usuários ativos, assinatura), paginada e filtrável, sem quebrar o isolamento (caminho próprio e auditado).
62. Como super admin, quero editar os parâmetros globais (teste, tolerância, textos, contato de suporte, limites padrão, lista de IP) com versões, motivo e histórico, sem poder tirar o meu próprio IP nem esvaziar a lista.
63. Como operações, quero ver filas (outbox), rotinas e falhas de integração com a situação em palavra, para agir antes do cliente reclamar.
64. Como super admin, quero botões de emergência: revogar sessões de uma organização, de um usuário, de todos e de todos os administradores; suspender uma organização agora; desligar toda impersonação; cada um pedindo CONFIRMAR e motivo.
65. Como super admin, quero o roteiro de rotação de segredos ligado ao botão, para que rotacionar não dependa de memória.

## Implementation Decisions
- **Módulo novo `Plataforma`** (Domain, Application, Infrastructure, Interface) para administradores, perfis e permissões da plataforma, auditoria da plataforma, configurações globais, planos, assinaturas, cobrança, funcionalidades e comunicados. Ele usa `Organizacao`, `Identidade` e `Permissoes` só pela Application deles (nova aresta em `modules.dependencies.json`). Os módulos do app não referenciam `Plataforma`; o que o app precisa saber (estado de acesso da organização, funcionalidades ligadas, limites, comunicados) chega por uma porta pequena definida no Kernel ou em `Organizacao.Application` *(proposta: porta `IAcessoDaOrganizacao` lida por `Identidade` na sessão, e `IFuncionalidades` lida pelas rotas)*.
- **Identidade da plataforma separada (D14):** tabelas próprias (`plataforma_administradores`, credenciais e sessões de administrador) sem `organizacao_id` e sem RLS; a credencial da aplicação do app não tem privilégio nelas; o acesso é por um papel próprio *(proposta: `flow4tech_plataforma`, criado pelo migrador como `flow4tech_operador`, com `PLATFORM_DATABASE_URL`)*. Token no realm `control` (chave `ControlKey`, audiência `control`), já reservado em Identidade: um token não vale no outro realm. Mesmo hash de senha, mesma proteção de login (5 tentativas) e mesmo padrão de sessão curta com renovação (ADR-010).
- **Restrição por IP na API** para toda rota `/control` (lista na configuração da plataforma, endereço real do cliente atrás do proxy conforme F4-0263); fora da lista a resposta é a mesma recusa genérica.
- **Autorização da plataforma:** as 35 permissões de `02d` §4 com os cinco perfis de fábrica, decididas pelo mesmo motor (`IAuthorizationEngine`, ADR-006) num catálogo próprio; rotas `/control` declaram sessão de administrador e permissão. Escopo por organização aplicado no servidor. Super admin único e protegido; só ele libera bloqueada (regra de F12 por cima da permissão `assinatura:reativar`, achado 3 do protótipo).
- **Auditoria da plataforma:** trilha própria, append-only, encadeada por hash como `IAuditLog`, mesma unidade de trabalho do ato, verificável pelo `AuditChainVerifier`. Ato da plataforma que mexe numa organização grava também na auditoria daquela organização ("administrador da plataforma ...").
- **Console reaproveitado:** criar organização, revogar sessões, suspender e reativar usam `OperacaoDePlataforma` e `OperacaoDeSessoes` já existentes; o console continua existindo para o primeiro super admin (`operar criar-super-admin`) e para emergência sem tela.
- **Assinatura:** máquina de estados pura em `Plataforma.Domain` com os cinco estados e as transições de F12 (tabela abaixo, se o dono aprovar). Cada assinatura guarda estado, modo da suspensão, período pago até, fim do teste, tolerância e exceção efetivas, agendamentos. Rotinas agendadas (`IBackgroundJobs`) aplicam fim de teste, fim de tolerância, agendamentos e cancelamento no instante certo, idempotentes. O acesso derivado é um de três: `total`, `leitura` (só GET e exportação), `nenhum`; `organizacoes.suspensa_em` vira um caso de `nenhum`/`leitura` sem quebrar o console. A sessão do app lê o acesso a cada requisição, sem cache (como a suspensão hoje); escrita em `leitura` é recusada no servidor com um código próprio que o front traduz na tela informativa.
- **Limites (planos):** limites de usuários e unidades verificados na Application do app no momento da criação, com valores do servidor, na mesma unidade de trabalho (trava da linha da organização, como a criação do dono).
- **Funcionalidades:** chave por funcionalidade, resolvida plano → organização → unidade (exceção vence); o app recebe a lista ligada na sessão e o servidor recusa a rota desligada.
- **Comunicados:** guardados na plataforma, entregues ao app pela porta; leitura por usuário guardada como dado da organização (RLS).
- **Impersonação:** o administrador pede, a Application da plataforma valida a política e emite uma sessão do realm `app` com marcas `imp` (id do administrador), modo e fim; `SessaoParaRequisicao` recusa escrita no modo leitura e expira no fim; o contexto de auditoria do app grava o administrador como ator real e o usuário imitado como contexto; a organização recebe um registro de entrada e saída. Uma chave global (botão de emergência) desliga toda impersonação e encerra as sessões abertas.
- **Front `control`:** app React como `app` (Vite, TanStack Router e Query, design-system, api-client gerado), rota `/control`, só web; telas seguem `prototipos/control-tower.html` (U16). Ganha build, orçamento de bundle, cabeçalhos e e2e como o `app`.
- **Cockpit:** consultas agregadas por caminho próprio da plataforma, sem desligar a RLS: a credencial da plataforma lê só agregados (visões ou funções `SECURITY DEFINER` declaradas na lista do teste de arquitetura).
- **Rotação de segredos:** o botão não troca segredo sozinho (segredo só por variável de ambiente); ele revoga sessões e mostra o roteiro do runbook. *(proposta)*

## Decisões do dono
Decididas pelo dono em 2026-12-20: as quatro recomendações abaixo foram aprovadas como estão.
1. **Preços e limites dos planos** (F4-0285). Recomendação: o catálogo é dado editável na tela, então o código não espera o número. Começar com um plano único "Piloto" sem preço e sem limite para a casa atual, e definir os planos de venda depois, pela tela. Se quiser número já: Essencial 1 unidade/10 usuários, Profissional 3/30, Rede ilimitado (preços a definir).
2. **Tabela de estados da assinatura** (F4-0286). Recomendação: adotar F12 como está (em teste, ativa com tolerância, suspensa com modo escolhido, bloqueada só o super admin libera, encerrada final), padrões 30 dias de teste, 5 dias de tolerância, fim do teste vira suspensa só leitura, janela de leitura de 90 dias após encerrada; limites `[L]` do protótipo (prorrogar 30/15 dias, cortesia 60, exceção 15, ajuste 20%) como configuração.
3. **Quem pode impersonar** (F4-0288). Recomendação: super admin sem restrição (D15) e Suporte com política padrão só leitura, até 30 minutos, motivo obrigatório, só organizações atribuídas; escrita só por concessão individual do super admin (`suporte:impersonar_escrita`).
4. **Cobrança manual ou provedor** (F4-0287). Recomendação: manual agora (registrar pagamento com referência do Pix/boleto), atrás de uma porta de cobrança que um provedor implemente depois (Asaas ou Pagar.me quando houver mais de ~10 clientes); sem dado de cartão no sistema.

Decididas pelo dono em 2026-12-21:
5. **Impersonação em organização suspensa ou bloqueada:** permitida, mas só leitura, mesmo pedida em modo escrita (a assinatura recusa a escrita; encerrar a impersonação passa; exportação segue negada).
6. **Pagamento:** soma 30 dias a partir do maior entre o vencimento e hoje, e reativa a organização suspensa (nunca solta a trava de emergência do console).
7. **Ajuste de cobrança:** só desconto; teto de 20% para quem não é super admin (o super sem teto).
8. **Orçamento de JS do `control`:** 190 kB gzip no total (`frontend/control/bundle-budget.json`).

## Em aberto
- **Lista de IP da Control Tower não filtra pessoas:** front e app chegam à API por reescrita da Vercel, e a API vê o IP de saída da Vercel. Opções: proxy próprio que escreva `X-Forwarded-For` (como o Caddy do F4-0263) ou `control` chamando a API direto (exige CORS e cookie entre sítios).
- **Retenção de dados padrão de 12 meses:** valor do protótipo; a spec não define.
- **Organização nova sem plano:** nasce sem plano (1 unidade, usuários sem limite) até alguém escolher o plano.

## Testing Decisions
- Bom teste olha só comportamento externo: o que a rota responde e o que fica gravado, nunca a classe interna.
- Seams, do mais alto para o mais baixo: (1) **rota HTTP autenticada contra PostgreSQL real** (padrão `*EndpointsTests` com `WebApplicationFactory`; prior art `ConsoleDeOperacaoEndpointsTests`, `DoisTenantsEndpointsTests`), para todo ticket de back; (2) **regras puras em unitário** para a máquina de estados da assinatura, a resolução de funcionalidades e a política de impersonação (FsCheck nas transições: nenhuma sequência de ações leva a estado fora da tabela); (3) **componente do front** (Vitest + Testing Library, prior art `frontend/app`) e **e2e com axe** para as telas.
- Cada rota nova: caso permitido, caso negado por permissão, caso fora do escopo do administrador e token do realm errado (app em `/control` e control no app).
- Isolamento: a suíte por contrato (F4-0248) passa a ver as rotas `/control` como globais declaradas; impersonação ganha caso de organização cruzada.
- Por ticket roda só a área alterada (memória "testes por área"); a suíte inteira e o CI rodam uma vez no fechamento (F4-0289).

## Tabela proposta dos estados (para a decisão 2)
| De \ Para | ativa | suspensa | bloqueada | encerrada |
|---|---|---|---|---|
| em_teste | converter, fim do teste (se configurado) | suspender, fim do teste (padrão) | - | cancelar |
| ativa | - | suspender, fim da tolerância | bloquear | cancelar (fim do período pago) |
| suspensa | reativar, pagamento | - | bloquear | cancelar, suspensão longa |
| bloqueada | reativar (só super admin) | reativar para suspensa (só super admin) | - | encerrar |
| encerrada | - | - | - | - (final) |

Acesso: em_teste e ativa total; suspensa leitura ou nenhum (escolhido); bloqueada nenhum; encerrada leitura na janela, depois nenhum. Impersonação e exportação LGPD valem em todos.

## Out of Scope
- 2FA (risco aceito), host separado para `control` (previsto, não agora), provedor de cobrança automático (porta só), nota fiscal da assinatura, painel de restauração de backup pela tela (o runbook segue), versão celular da Control Tower, notificações da plataforma (bolinha), detecção de anomalia automática.

## Further Notes
- IDs: F4-0274 é a spec; os tickets são F4-0275..F4-0289. O chat da Fase 5 trabalha no mesmo dev-v2; em colisão de ID, os da S-09 são renumerados no merge.
- Trabalho em worktree próprio (`../Flow4Tech-S09`), sem push; a integração no dev-v2 e o CI ficam para o fechamento.
