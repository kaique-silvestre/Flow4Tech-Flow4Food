# Console de operação (F4-0250)

Comandos de operador executados NO SERVIDOR, por uma pessoa: criar organização, reemitir credencial, revogar sessões, desativar conta, suspender e reativar organização, verificar a cadeia de auditoria. Não existe rota HTTP nem tela (a Control Tower é a Fase 6 e reaproveita `OperacaoDePlataforma`, `OperacaoDeSessoes`, em `Identidade.Application`). Só nomes de variáveis aqui; os valores ficam no Railway.

## Credencial própria

- O console conecta com o papel `flow4tech_operador` (criado SEM login pela migração `0270`), nunca com o da aplicação. Ele herda o que `flow4tech_app` pode (a RLS continua valendo; cada comando abre o contexto da organização alvo) e soma só: UPDATE de `suspensa_em`/`suspensao_motivo` em `organizacoes` e a leitura do registro `operacao_organizacoes` (ids e chaves).
- A credencial da aplicação web NÃO ganhou privilégio: a migração tirou dela o UPDATE da linha inteira de `organizacoes` (ficou só `nome`), e ela não tem acesso a `operacao_organizacoes`.
- Dar login ao papel: o migrador, no deploy, quando existe `OPERATOR_DB_PASSWORD` (idempotente, como `APP_DB_PASSWORD`; mínimo de 24 caracteres, senão o deploy recusa com código 2). **O login só dura enquanto a variável existir**: num deploy SEM ela, se o papel TEM login, o migrador o deixa `NOLOGIN` com a senha apagada; se o papel já não tem login, o migrador não altera nada (só diz `has NO login`, e a credencial do dono não precisa de direito sobre o papel). Se o login existe e não pôde ser removido, o deploy FALHA (código 1) com `could NOT be removed`: o login continua aberto, corrija o direito da credencial do dono sobre o papel ou rode `ALTER ROLE flow4tech_operador NOLOGIN PASSWORD NULL` como superusuário. Ao remover, a senha antiga não volta se a variável voltar com outro valor; a saída diz `login of role flow4tech_operador REMOVED` (tinha login) ou `has NO login` (já não tinha). Sessões do papel que ainda estejam abertas: o migrador as encerra quando a credencial do dono pode (superusuário ou `pg_signal_backend`); se não puder, a saída diz `N open session(s) NOT ended ... until they disconnect` e elas duram até desconectar (o deploy não falha por isso). O papel da aplicação nunca é tocado. Uso normal em produção: variável AUSENTE; para operar, defina `OPERATOR_DB_PASSWORD`, faça o deploy do migrador, opere, REMOVA a variável e faça outro deploy (o login some). Com ou sem login, o migrador confere pelo catálogo que o papel é restrito (sem superusuário, BYPASSRLS, posse de tabela nem CREATE em `public`) e falha o deploy se não for.
- O console lê `OPERATOR_DATABASE_URL` (`postgres://...`) ou `ConnectionStrings__Operator`. Se faltar, sai com código 2 e não usa `DATABASE_URL`.
- `OPERATOR_DATABASE_URL` NUNCA é definida no serviço web (nem como variável permanente): só no ambiente da sessão de quem opera.

## Como executar

Mesma imagem da API, SOMENTE em sessão interativa (terminal aberto por uma pessoa). Nunca como comando de deploy, pre-deploy, cron ou job: os logs da plataforma guardariam a credencial temporária. Ao terminar, limpe o terminal (`clear`) e o histórico de rolagem. Como trava, os comandos que mostram credencial (`criar-organizacao`, `reemitir-credencial`, `criar-super-admin`) recusam (código 2, nada é gravado) quando a saída padrão não é um terminal; só `--permitir-saida-redirecionada` contorna, sabendo que a saída fica capturada.

```
dotnet Flow4Tech.Api.dll operar <comando> --operador <nome> [--opção valor ...]
```

`--operador` é obrigatório (3 a 80 letras, números, `. _ @ -`; use seu nome/e-mail) e vai na auditoria de todo comando. Saída: código 0 feito ou já estava no estado pedido; 1 recusado ou falhou; 2 argumentos ou configuração inválidos (nada é gravado).

| Comando | Opções | Efeito |
|---|---|---|
| `criar-organizacao` | `--chave K --nome N --unidade N --dono-email E --dono-nome N` | cria organização, primeira unidade e o dono com credencial temporária |
| `suspender-organizacao` | `--organizacao ID --motivo TEXTO` | suspende (até 500 caracteres de motivo) |
| `reativar-organizacao` | `--organizacao ID` | volta ao normal |
| `criar-super-admin` | `--nome N --email E` | cria O super admin da Control Tower (único, protegido) com credencial temporária; repetir com o mesmo e-mail não faz nada; outro e-mail com um já existente é recusado (F4-0275). Usa a credencial da plataforma: o papel do operador é membro de `flow4tech_plataforma`, ou defina `PLATFORM_DATABASE_URL` |
| `reemitir-credencial` | `--organizacao ID --conta ID` | nova credencial temporária para conta que ainda deve trocá-la e nunca teve sessão |
| `revogar-sessoes` | `--organizacao ID [--conta ID]` ou `--todas --confirmo REVOGAR-TODAS-AS-SESSOES` | encerra as sessões vivas da conta, da organização ou de todas; `--conta` que não existe na organização falha (código 1) |
| `desativar-conta` | `--organizacao ID --conta ID --motivo TEXTO` | desativa a conta, encerra as sessões dela e audita o operador e o motivo (até 500 caracteres); recusa o último dono ativo |
| `verificar-auditoria` | `--organizacao ID` ou `--todas` | verifica a cadeia de hash da auditoria de uma organização ou de todas; código 1 se houver violação |

## Criar organização

1. Escolha a CHAVE de idempotência (você a inventa e anota, ex. `piloto-bar-do-ze`; 3 a 100 letras, números, `. _ -`). Repetir o comando com a mesma chave não duplica nada: devolve a mesma organização e NÃO mostra credencial.
2. A saída traz `organizacao`, `unidade`, `dono` e `credencial-temporaria`. A credencial aparece UMA vez, só na saída padrão, e não é guardada em log, auditoria, arquivo nem banco (só o hash). Entregue-a à pessoa por canal seguro e apague do terminal.
3. A pessoa entra com o e-mail do dono e a credencial; só consegue trocar a senha (obrigatório) e a credencial vence em 72 h (`Flow4Tech__Identidade__CredencialTemporariaHoras`).
4. Repetir a chave com valores diferentes dos já gravados (e-mail do dono, nome da organização ou da unidade) NÃO altera nada: a saída diz que os valores gravados foram mantidos e qual argumento difere (código 1). Para corrigir um valor use o fluxo normal do produto; a chave só serve para repetir o MESMO pedido.
5. O dono e o vínculo com a unidade são gravados na MESMA transação: não existe dono sem vínculo. Se o comando morrer em qualquer ponto (depois da reserva da chave, depois da organização, depois do dono), repita o MESMO comando com a MESMA chave: ele continua de onde parou (reaproveita organização e unidade, cria o dono que falta) e, se o dono já existia, repara o vínculo ausente quando a organização tem uma única conta, o dono, sem nenhum vínculo.
6. Credencial perdida (a pessoa nunca recebeu ou o terminal foi fechado antes de anotar): `reemitir-credencial --operador N --organizacao ID --conta ID` (o id do dono aparece na criação). Gera outra credencial, invalida a anterior, mostra a nova UMA vez e audita com o operador (`conta:reemitir-credencial`). É recusado (código 1) para toda conta que já tenha tido sessão, já tenha trocado a credencial, esteja inativa ou não tenha credencial temporária: não serve para assumir conta em uso. Hoje não existe recuperação por e-mail (o provedor não está ligado): não prometa isso à pessoa.

## Suspender e reativar

A decisão é do servidor, lida da linha da organização em TODA requisição, login (qualquer porta, inclusive Google) e renovação, sem cache: outro processo vê a mudança na chamada seguinte. Pessoas da organização suspensa recebem a mesma recusa genérica de sempre (401).

O que a suspensão NÃO impede, porque nenhum desses caminhos gera sessão: aceitar um convite pendente, usar um link de recuperação de senha e os trabalhos em segundo plano (varredura do outbox, reconciliação de estoque, resumo do dia), que continuam rodando para a organização. Quem precisa de silêncio total deve também revogar convites e esperar os jobs, ou tratar caso a caso. Nenhum dado é apagado; as sessões não são revogadas, então `reativar` restaura os acessos que ainda estavam dentro dos prazos. Para encerrar também as sessões, suspenda e depois `revogar-sessoes --organizacao`.

## Revogar sessões

A sessão revogada é recusada na chamada seguinte (a linha da sessão manda, ADR-010) e o refresh dela morre junto. `--todas` afeta todas as organizações e só roda com a confirmação exata. Ids reservados por uma criação que nunca fez a organização são pulados; se alguma organização falhar, as outras são feitas, a saída lista os ids que falharam e o código é 1 (repita o comando). Cada organização afetada recebe um registro `sessao:revogar-por-operador` com o operador e a quantidade.

## Desativar conta

`desativar-conta --operador N --organizacao ID --conta ID --motivo TEXTO`. Numa ÚNICA transação a conta fica inativa (o histórico e a auditoria dela ficam), as sessões vivas são encerradas (a próxima chamada de qualquer sessão dela é recusada; o login também), os convites ainda pendentes que ELA criou são revogados (aceitar um convite não olha quem o criou, então continuariam criando contas; a saída diz quantos) e as recuperações de senha pendentes dela são invalidadas. **O que NÃO se desfaz**: outras contas que ela criou ou alterou, perfis e permissões que concedeu, convites já aceitos e dados que gravou: revise-os pela auditoria da conta. Respostas: conta que não existe na organização (inclusive a de OUTRA organização) → `account not found`, código 1, nada muda; organização inexistente → código 1; conta que já estava inativa → `ja estava inativa`, código 0, nada é gravado de novo; último dono ativo → recusado (código 1) e a recusa é auditada como `negado` (`conta:desativar-por-operador`, com `recusa: UltimoDono`): a organização nunca fica sem dono ativo, nomeie outro dono antes. **Não há como desfazer hoje**: nenhum comando, rota ou tela reativa uma conta (decisão de produto, do dono do sistema); o comando avisa disso na saída. Por isso confirme o id da conta antes (a lista de contas da organização mostra id e nome) e escreva o motivo com cuidado. Não existe rota HTTP nem tela para isto.

## Verificar a auditoria

`verificar-auditoria --operador N --organizacao ID` (ou `--todas`). Uma linha por organização: `<id>: ok (N registros)` ou `<id>: VIOLATION <tipo> at sequence <n> (...)`; nunca imprime conteúdo de auditoria. O verificador relata no máximo 100 violações por organização: se a contagem chegar nisso a linha diz `100 or more`. Código 0 se todas estão íntegras, 1 se alguma tem violação ou falhou por QUALQUER erro (a linha diz `FAILED to verify`, sem a mensagem do erro; as demais são verificadas mesmo assim). Tipos: `Altered` (conteúdo mudou), `Removed` (buraco na sequência), `Reordered`, `Truncated` (o fim sumiu, contra a âncora guardada). O verificador guarda o próprio estado como o job recorrente faria (âncora em `auditoria_verificacao` e um evento do outbox por violação distinta, sem repetir o mesmo) e, como o job, não grava registro de auditoria: ler não muda dado da organização. Violação é incidente: ver o plano de incidentes. Limite conhecido: a primeira verificação de uma organização não tem âncora; quem reescreve a tabela inteira com os hashes recalculados só é pego contra uma cópia fora do banco.

## Auditoria

`operacao:criar-organizacao`, `operacao:suspender-organizacao`, `operacao:reativar-organizacao`, `conta:reemitir-credencial`, `conta:desativar-por-operador` (com `depois.operador`, `motivo` e `convitesRevogados`; também `negado` na recusa do último dono), `sessao:revogar-por-operador` e `conta:criar` do dono (com `operador`). Ficam na cadeia de hash da própria organização, na mesma transação da mudança.

## Chave de assinatura (partida do servidor)

O servidor web NÃO sobe sem `Flow4Tech__Tokens__AppKey` (obrigatória, mínimo de 32 bytes; `AppKeyPrevious` e `ControlKey`, quando existem, têm a mesma regra) fora de Development/Testing: a partida termina com código 2 e a mensagem `startup: invalid token configuration ...` com o NOME da variável e a regra, nunca o valor. O console (`operar`), o migrador e a geração do contrato OpenAPI não precisam da chave e seguem funcionando sem ela.

## Provas

`ConsoleDeOperacaoEndpointsTests` (PostgreSQL real, dois hosts como dois processos e o processo real de `dotnet Flow4Tech.Api.dll operar`).

## Rotação de segredos
O botão "Rotacionar segredos" do Control Tower (Operação > Emergência, só o super admin) revoga todas as sessões (as de todas as organizações e as dos outros administradores) e mostra estes passos; ele NÃO troca segredo nenhum, quem tem o host troca:
1. Gere o valor novo de cada segredo (`openssl rand -base64 48` para chaves; `openssl rand -hex 24` para senhas de banco).
2. Chave do app: mova o valor atual para `Flow4Tech__Tokens__AppKeyPrevious`, ponha a nova em `Flow4Tech__Tokens__AppKey` e faça o deploy; depois de 6 minutos remova `AppKeyPrevious`.
3. Chave do control: troque `Flow4Tech__Tokens__ControlKey` (diferente de `AppKey` e `AppKeyPrevious`) e faça o deploy.
4. Senhas de banco: troque `APP_DB_PASSWORD` e `PLATFORM_DB_PASSWORD` no ambiente e rode o migrador no deploy (ele aplica a senha nova nos papéis).
5. Confira `/health/ready` e entre de novo no app e no Control Tower.
O texto dos passos vive em `EmergenciaDaPlataforma.RoteiroDeRotacao`; um teste confere que este trecho existe.
