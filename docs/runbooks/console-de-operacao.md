# Console de operação (F4-0250)

Comandos de operador executados NO SERVIDOR, por uma pessoa: criar organização, revogar sessões, suspender e reativar organização. Não existe rota HTTP nem tela (a Control Tower é a Fase 6 e reaproveita `OperacaoDePlataforma`, `OperacaoDeSessoes`, em `Identidade.Application`). Só nomes de variáveis aqui; os valores ficam no Railway.

## Credencial própria

- O console conecta com o papel `flow4tech_operador` (criado SEM login pela migração `0270`), nunca com o da aplicação. Ele herda o que `flow4tech_app` pode (a RLS continua valendo; cada comando abre o contexto da organização alvo) e soma só: UPDATE de `suspensa_em`/`suspensao_motivo` em `organizacoes` e a leitura do registro `operacao_organizacoes` (ids e chaves).
- A credencial da aplicação web NÃO ganhou privilégio: a migração tirou dela o UPDATE da linha inteira de `organizacoes` (ficou só `nome`), e ela não tem acesso a `operacao_organizacoes`.
- Dar login ao papel: o migrador, no deploy, quando existe `OPERATOR_DB_PASSWORD` (idempotente, como `APP_DB_PASSWORD`; mínimo de 24 caracteres, senão o deploy recusa com código 2). Sem a variável o migrador diz que o papel fica SEM login e o console não conecta. Com ou sem login, o migrador confere pelo catálogo que o papel é restrito (sem superusuário, BYPASSRLS, posse de tabela nem CREATE em `public`) e falha o deploy se não for.
- O console lê `OPERATOR_DATABASE_URL` (`postgres://...`) ou `ConnectionStrings__Operator`. Se faltar, sai com código 2 e não usa `DATABASE_URL`.
- `OPERATOR_DATABASE_URL` NUNCA é definida no serviço web (nem como variável permanente): só no ambiente da sessão de quem opera.

## Como executar

Mesma imagem da API, SOMENTE em sessão interativa (terminal aberto por uma pessoa). Nunca como comando de deploy, pre-deploy, cron ou job: os logs da plataforma guardariam a credencial temporária. Ao terminar, limpe o terminal (`clear`) e o histórico de rolagem. Como trava, os comandos que mostram credencial (`criar-organizacao`, `reemitir-credencial`) recusam (código 2, nada é gravado) quando a saída padrão não é um terminal; só `--permitir-saida-redirecionada` contorna, sabendo que a saída fica capturada.

```
dotnet Flow4Tech.Api.dll operar <comando> --operador <nome> [--opção valor ...]
```

`--operador` é obrigatório (3 a 80 letras, números, `. _ @ -`; use seu nome/e-mail) e vai na auditoria de todo comando. Saída: código 0 feito ou já estava no estado pedido; 1 recusado ou falhou; 2 argumentos ou configuração inválidos (nada é gravado).

| Comando | Opções | Efeito |
|---|---|---|
| `criar-organizacao` | `--chave K --nome N --unidade N --dono-email E --dono-nome N` | cria organização, primeira unidade e o dono com credencial temporária |
| `suspender-organizacao` | `--organizacao ID --motivo TEXTO` | suspende (até 500 caracteres de motivo) |
| `reativar-organizacao` | `--organizacao ID` | volta ao normal |
| `reemitir-credencial` | `--organizacao ID --conta ID` | nova credencial temporária para conta que ainda deve trocá-la e nunca teve sessão |
| `revogar-sessoes` | `--organizacao ID [--conta ID]` ou `--todas --confirmo REVOGAR-TODAS-AS-SESSOES` | encerra as sessões vivas da conta, da organização ou de todas |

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

## Auditoria

`operacao:criar-organizacao`, `operacao:suspender-organizacao`, `operacao:reativar-organizacao`, `conta:reemitir-credencial` (com `depois.operador`, e `motivo` ao suspender), `sessao:revogar-por-operador` e `conta:criar` do dono (com `operador`). Ficam na cadeia de hash da própria organização, na mesma transação da mudança.

## Provas

`ConsoleDeOperacaoEndpointsTests` (PostgreSQL real, dois hosts como dois processos e o processo real de `dotnet Flow4Tech.Api.dll operar`).
