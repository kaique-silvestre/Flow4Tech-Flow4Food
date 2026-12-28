# Troca de segredos (F4-0251)

Só nomes; nenhum valor aqui. Inventário tirado do código e da configuração em 2026-12-20 (API, migrador, console, ferramentas, workflows, compose, `Dockerfile*`, `.railway/railway.ts`). Quais destas variáveis existem de fato no Railway não foi conferido (sem acesso): confira os NOMES com o dono no painel (`railway variable list` mostra os valores; não rode com a tela compartilhada).

**Planejada** = ninguém viu o valor; pode ter janela. **Emergência** = vazou; sem janela, e depois `revogar-sessoes` ou derrubar conexões.

## Regras

- Um segredo por vez, um ambiente por vez, staging antes. Valores diferentes em cada ambiente.
- Gere e envie sem mostrar: `openssl rand -hex 24 | railway variable set NOME --stdin -s flow4tech-api -e <ambiente> --skip-deploys`. Depois faça o deploy pelo painel. Nunca em linha de comando, chat ou log.
- Para poder voltar, guarde o valor anterior no cofre do dono até conferir. Em emergência o valor antigo NÃO volta.
- **Rollback do Railway restaura também as variáveis do deploy antigo** ([fonte](https://docs.railway.com/deployments/deployment-actions)): depois de uma troca, não use rollback para um deploy anterior a ela; reverta o código e faça deploy novo.
- Anote data, segredo, ambiente e quem trocou. Faça uma troca ensaiada a cada `[PREENCHER: meses]`.

## Inventário

| Segredo | Onde vive | Quem usa | Quem sente a troca |
|---|---|---|---|
| `Flow4Tech__Tokens__AppKey` (e `...AppKeyPrevious`) | Railway, `flow4tech-api` | API | ninguém é deslogado |
| `APP_DB_PASSWORD` (dentro de `DATABASE_URL` / `ConnectionStrings__Default`) | Railway, `flow4tech-api` | migrador, API | **erros 500 até a versão nova assumir** |
| `OPERATOR_DB_PASSWORD` (dentro de `OPERATOR_DATABASE_URL` / `ConnectionStrings__Operator`, que só existe na sessão do operador) | Railway (migrador), **só enquanto se opera**; cofre do dono | console | só o console |
| senha do dono do banco (`MIGRATION_DATABASE_URL` / `ConnectionStrings__Migration`, e as variáveis do serviço PostgreSQL) | Railway, serviço PostgreSQL | migrador, backup, operador | banco reinicia |
| `Flow4Tech__Identidade__Google__ClientSecret` (opcional; sem ClientId o Google fica desligado) | Railway e Google Cloud | API | quem estiver no meio do login com Google |
| `ASSISTENTE_MASTER_KEY` (opcional; sem ela o assistente de IA fica indisponível; gere com `openssl rand -base64 32`) | Railway, `flow4tech-api` | API | **toda casa cola a chave de IA de novo**; não há janela com as duas |
| `Flow4Tech__Tokens__ControlKey` (reservada; nenhuma rota usa) | não definir | - | ninguém |
| `BACKUP_DATABASE_URL`, `BACKUP_AGE_RECIPIENT`, `BACKUP_S3_ENDPOINT`, `BACKUP_S3_BUCKET`, `BACKUP_S3_ACCESS_KEY_ID`, `BACKUP_S3_SECRET_ACCESS_KEY` | GitHub, **segredos** do Environment `backup` (ainda não criados) | `backup.yml` (lê as seis de `secrets.*`) | só o backup |
| chave privada `age` (par de `BACKUP_AGE_RECIPIENT`, chave pública, guardada como segredo do mesmo jeito) | offline, com o dono | quem restaura | cópias antigas continuam presas à chave antiga |
| acesso às contas Railway, GitHub, Vercel, Google, registro de domínio; chaves SSH | dono | pessoas | quem usa a conta |

Não são segredo, mas moram perto: `BACKUP_S3_PREFIX` (variável do repositório, `vars.*`), `Flow4Tech__Identidade__Google__ClientId`, `PROXY_CONFIAVEL`, `API_UPSTREAM`, `GIT_SHA`, `PORT`.

`GITHUB_TOKEN` dos workflows é gerado e descartado pelo GitHub a cada execução: não há o que trocar.

Valores públicos e descartáveis, só para máquina local e CI: senhas de `docker-compose.yml`, `E2E_SEED_*`, `CARGA_*`, `RESTORE_*`, `OWNER_PASSWORD`/`TOKEN_KEY` do ensaio em `scripts/outra-nuvem`. **Nunca os use fora da máquina local**; se algum estiver em staging ou produção, trate como vazado.

Não existe hoje segredo de e-mail, CAPTCHA nem pagamento: nenhum desses provedores está ligado.

## `Flow4Tech__Tokens__AppKey`: assinatura dos tokens de acesso

Mínimo de 32 bytes. Gere com `openssl rand -base64 48`.

**Planejada** (com janela): ponha o valor atual em `Flow4Tech__Tokens__AppKeyPrevious`, o novo em `AppKey`, deploy. Passados 6 minutos do fim do deploy (token de 5 min mais 30 s de folga), apague `AppKeyPrevious` (`railway variable delete Flow4Tech__Tokens__AppKeyPrevious -s flow4tech-api -e <ambiente>`) e faça outro deploy.

**Emergência**: só o novo em `AppKey`, sem `AppKeyPrevious`; deploy; depois `operar revogar-sessoes --operador NOME --todas --confirmo REVOGAR-TODAS-AS-SESSOES`.

- **Efeito**: ninguém precisa entrar de novo, nem sem `AppKeyPrevious`. O token velho leva 401, o app renova pelo cookie (que não depende da chave) e segue. Quem desloga é a revogação. Login com Google em andamento (até 10 min) recomeça.
- **Conferir**: deploy no ar; um aparelho já logado segue trabalhando; um login novo funciona.
- **Voltar**: ponha o valor antigo em `AppKey` e faça deploy; as sessões continuam. Nunca em emergência.
- **Se a chave faltar ou for curta** (ou `AppKeyPrevious`/`ControlKey` curta), a API termina na partida com código 2 e o log diz `startup: invalid token configuration, the host will not start: ...`, com o nome da variável e a regra, nunca o valor. Corrija a variável e faça deploy. O migrador e o console não precisam da chave.
- Histórico: em 2026-12-20, antes do F4-0267, um contêiner com chave curta recusou a partida mas ficou de pé quase 2 min, até ser removido à mão. Não foi reproduzido, nem no F4-0267 nem no segundo ensaio. Na dúvida, vale o healthcheck, não o estado do contêiner.

## `APP_DB_PASSWORD`: senha da aplicação no banco

O PostgreSQL aceita uma senha por papel: **não há janela com as duas**. O migrador troca a senha no pre-deploy, com a versão antiga ainda atendendo. Faça com a casa fechada.

1. `openssl rand -hex 24 | railway variable set APP_DB_PASSWORD --stdin -s flow4tech-api -e <ambiente> --skip-deploys`. `DATABASE_URL` é montada por referência; se estiver escrita à mão, troque também.
2. Deploy. O log do pre-deploy deve dizer `role flow4tech_app has LOGIN and the configured password` e `application credential verified`.
3. **Emergência**: derrube as conexões abertas com a senha velha, com a credencial do dono:
   `SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity WHERE usename = 'flow4tech_app';`

- **Efeito**: ninguém é deslogado. Entre o pre-deploy e a versão nova assumir, a versão antiga usa só as conexões que já tinha: sob carga, a maioria das chamadas dá 500. **`/health/ready` continua 200 nesse período.** Depois do passo 3, a versão nova pode dar um 500 isolado por conexão morta.
- **Por que o `/health/ready` engana**: *observado* no ensaio: a senha velha foi recusada em conexão nova, a versão antiga seguiu respondendo 200 com pouco tráfego e 500 sob carga, e o `ready` dela só virou 503 quando derrubamos as conexões abertas. *Inferido*, não confirmado no log da API antiga: o `ready` reaproveita uma conexão do pool aberta antes da troca, e o PostgreSQL só confere a senha ao conectar; as chamadas que precisam de conexão nova falham.
- **Se o deploy novo falhar** depois do migrador, a versão antiga fica quebrada no ar: corrija e suba, ou volte a senha.
- **Conferir**: login real e algumas telas; nenhum `28P01` no log.
- **Voltar**: ponha o valor antigo em `APP_DB_PASSWORD` e faça deploy. Só rollback do deploy não serve.

## `OPERATOR_DB_PASSWORD`: console de operação

Mínimo de 24 caracteres (menos que isso o pre-deploy recusa, código 2). **Em uso normal a variável fica AUSENTE e o console, sem login.** Senha nova a cada uso.

1. **Abrir**: gere a senha no cofre, ponha a variável e faça deploy. O pre-deploy diz `role flow4tech_operador has LOGIN and the configured password`. Monte a `OPERATOR_DATABASE_URL` no cofre.
2. **Fechar**: apague a variável (`railway variable delete OPERATOR_DB_PASSWORD -s flow4tech-api -e <ambiente>`) e faça deploy. Só apagar não basta: quem tira o login é o migrador.
3. **Emergência** (senha vazou): feche já. Precisa do console: abra de novo com outra senha. Confira a auditoria de `operacao:%`, `sessao:revogar-por-operador`, `conta:reemitir-credencial` e `conta:desativar-por-operador`. Esse papel lê os dados de qualquer organização, e leitura não fica na auditoria.

- **Conferir que fechou**, no log do pre-deploy:
  - `login of role flow4tech_operador REMOVED (password cleared)`: tirou agora. `N open session(s) ended`: encerrou as abertas. Se disser `NOT ended`, derrube com a credencial de um superusuário: `SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity WHERE usename = 'flow4tech_operador';`
  - `has NO login (nothing to remove)`: já estava fechado.
  - `could NOT be removed`: o **deploy falha** (código 1) e o login segue aberto. Corrija o direito da credencial do dono sobre o papel ou rode, como superusuário, `ALTER ROLE flow4tech_operador NOLOGIN PASSWORD NULL`; depois, novo deploy.
- **Trocar** só o valor, com a variável presente, não encerra sessões já abertas: feche e abra.
- **Rollback** para um deploy feito com o console aberto pode trazer a variável, e o login, de volta: confira o pre-deploy.
- **Efeito**: nenhum para os usuários. **Conferir que abriu**: `operar reativar-organizacao --operador NOME --organizacao ID` numa organização NÃO suspensa responde `nao estava suspensa`, código 0, e não muda nada.
- **Voltar**: não há o que voltar; gere outra senha.

## Senha do dono do banco

Pode tudo: ignora a RLS. Está no ambiente do serviço da API (ADR-009), então **vazamento das variáveis da API inclui esta**.

1. Painel do Railway: serviço PostgreSQL, aba Database, Config, Connection, **Regenerate** ([guia oficial](https://railway.com/guides/rotate-database-credentials)). Não edite a variável nem rode `ALTER USER` no Railway: cada um muda só um lado.
2. O banco reinicia e derruba todas as conexões; serviços que usam referência são reimplantados. Confira que a API subiu e que o pre-deploy passou.
3. Atualize as cópias: `BACKUP_DATABASE_URL` no GitHub e o cofre do dono.

- **Efeito**: o sistema para durante o reinício. Sessões de usuários não se perdem. **Conferir**: pre-deploy sem `28P01`, `/health/ready` e login real. **Voltar**: a senha antiga não volta; gere outra.
- **Antes, faça um `pg_dump`**: produção não tem backup.
- Não ensaiado no Railway. Fora dele (contêiner comum): `ALTER ROLE postgres PASSWORD '...'` e depois `MIGRATION_DATABASE_URL`.

## Google (`ClientSecret`)

Só se o login com Google estiver ligado. O Google aceita dois segredos ao mesmo tempo ([fonte](https://support.google.com/cloud/answer/15549257)): Clients > **Add secret**; troque a variável; deploy; teste o login com Google; **Disable** no antigo; depois exclua. Emergência: desative o antigo logo. Voltar: **Enable** no antigo enquanto não foi excluído. Não ensaiado.

## Backup (quando existir)

- **Endereço e nome do bucket** (`BACKUP_S3_ENDPOINT`, `BACKUP_S3_BUCKET`): sozinhos não dão acesso; mudam só se trocar de bucket. Atualize os dois segredos, rode o workflow à mão e confira o objeto no bucket novo. Voltar: valores antigos.
- **Chaves do bucket**: crie a segunda no provedor, troque os dois segredos no Environment `backup`, rode o workflow à mão na branch padrão, confira o objeto, apague a antiga. Vazou: apague a antiga primeiro e revise o que foi lido; as cópias são cifradas.
- **`BACKUP_DATABASE_URL`**: muda junto com a senha do dono do banco. Conferir: execução verde. Enquanto não trocar, o backup falha.
- **Chave `age`**: gere outro par, troque `BACKUP_AGE_RECIPIENT`, rode um backup e **decifre-o**. Guarde a chave antiga enquanto houver cópia antiga. Vazou a privada: quem tiver as cópias lê tudo; apague ou recifre as antigas e trate o conteúdo como exposto, inclusive hashes de senha.

## Contas de provedor e SSH

Railway, GitHub, Vercel, Google e registro de domínio: senha nova, segundo fator ligado, encerrar outras sessões, apagar tokens e chaves SSH que não reconhece, revisar membros. **Quem entra no Railway lê todos os segredos da API**: conta Railway comprometida = trocar tudo desta página, nesta ordem: conta, senha do dono do banco, `APP_DB_PASSWORD`, `OPERATOR_DB_PASSWORD` (senha nova, só para operar), `AppKey`, Google, `revogar-sessoes --todas`, e feche o console. Quem entra no GitHub pode publicar código: revise commits, workflows e proteção de branch.

## Ensaios locais de 2026-12-20

**Primeiro, ANTES do F4-0267** (histórico: as linhas "chave curta" e "variável do operador removida" já não valem). Imagem do commit `15231eb3`, PostgreSQL 17, rede e contêineres próprios (`f4t-0251-*`, já removidos), valores gerados na hora. Migrador: `docker run --rm --network REDE -e MIGRATION_DATABASE_URL -e DATABASE_URL -e APP_DB_PASSWORD -e OPERATOR_DB_PASSWORD --entrypoint dotnet IMAGEM Flow4Tech.Migrator.dll`. API: a mesma imagem, com `DATABASE_URL`, `Flow4Tech__Tokens__AppKey` e, na janela, `Flow4Tech__Tokens__AppKeyPrevious`.

| Troca | Observado | Tempo |
|---|---|---|
| `AppKey` com `AppKeyPrevious` | token velho 200, renovação 200; a API ainda na chave velha recusa (401) o token novo | API nova pronta em 2,8 s |
| `AppKey` sem `AppKeyPrevious` | token velho 401; **renovação de sessão antiga 200, sem novo login** | 3,2 s |
| volta à chave antiga | token da chave nova 401; renovação 200 | menos de 4 s |
| chave curta | recusou e não abriu a porta, mas o contêiner não saiu em quase 2 min (removido à mão) | - |
| `APP_DB_PASSWORD` com a API antiga atendendo | senha velha recusada; 200 chamadas (40 ao mesmo tempo): **170 com erro 500**; tráfego leve: 8 de 126 com 500; `/health/ready` da antiga 200; API nova 200 com a mesma sessão | migrador 0,5 s; 4,7 s até a nova ficar pronta, incluído o teste de carga |
| conexões derrubadas (`pg_terminate_backend`) | antiga: só 500 e `ready` 503; nova: um 500 e depois 200 | imediato |
| `OPERATOR_DB_PASSWORD` | velha `28P01`, nova funciona, usuário não sente | migrador 0,7 s |
| variável do operador removida | migrador diz "WITHOUT login", mas o console **ainda entrou**; com `NOLOGIN` foi recusado (`28000`) | - |
| senha do dono (`ALTER ROLE`, fora do Railway) | migrador com a velha falha `28P01`, com a nova passa; API segue 200 | 2,4 s no total |

**Segundo, com o F4-0267**: imagem do commit `c7dee9d4`, mesmo modo, contêineres `f4t-0251b-*`, já removidos; máquina dividida com outros trabalhos.

| Passo | Observado | Tempo |
|---|---|---|
| `OPERATOR_DB_PASSWORD` removida, migrador de novo, com uma sessão do operador aberta | código 0, `REMOVED (password cleared); 1 open session(s) ended`; a sessão caiu; `rolcanlogin` = f; console recusado (`28P01`, código 1); sessões e login dos usuários 200 | migrador 0,7 s |
| migrador outra vez sem a variável | código 0, `has NO login (nothing to remove)` | - |
| variável de volta com outra senha | `has LOGIN and the configured password`; velha `28P01`, nova funciona; API no ar, 200 chamadas (40 ao mesmo tempo), todas 200 | migrador 0,8 s |
| `AppKey` ausente / curta | código 2, `startup: invalid token configuration ...` | 0,4 / 0,6 s |
| `AppKeyPrevious` curta / `ControlKey` curta | código 2, com o nome da variável | 0,4 / 0,3 s |

Não reensaiados depois do F4-0267: as trocas de `AppKey`, `APP_DB_PASSWORD` e senha do dono do banco. Nunca ensaiados: `NOT ended` e `could NOT be removed` (credencial do dono sem direito).

No Railway a janela do `APP_DB_PASSWORD` será maior que a local: inclui criar o contêiner e o healthcheck (até 60 s). **Ensaio em staging: pendente do ok do dono.** Também não ensaiados: Google, backup, `age`, Regenerate e os comandos `railway`.
