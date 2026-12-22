# Plano de incidentes (F4-0251)

Use com o incidente aberto: vá ao cenário, copie os comandos, volte para registrar. Comandos do console: [console-de-operacao.md](console-de-operacao.md). Troca de segredos: [segredos.md](segredos.md). Contato público: [contato-de-seguranca.md](contato-de-seguranca.md).

> **A PRODUÇÃO NÃO TEM NENHUM BACKUP DO BANCO** (decisão do dono, 2026-11-07, F4-0098). Se o volume do PostgreSQL for perdido ou apagado, **os dados acabaram: não há de onde restaurar**. O que dá para recuperar está no cenário E. Antes de mexer no banco durante um incidente, faça a cópia manual do passo "Evidências".

**O repositório é PÚBLICO.** Telefones, nomes de clientes, registros de incidente, dumps e evidências ficam FORA dele, em `[PREENCHER: local privado do dono]`. Os campos `[PREENCHER]` deste arquivo são preenchidos na cópia privada.

## Quem decide

| Papel | Quem | Decide |
|---|---|---|
| Dono | `[PREENCHER: nome e telefone]` | suspender cliente, parar o sistema, gastar, avisar cliente e ANPD |
| Operador (executa os comandos) | `[PREENCHER]` | conter SEV1 sem esperar o dono, se ele não atender em `[PREENCHER: minutos]` |
| Substituto | `[PREENCHER]` | os dois papéis acima na ausência |
| Advogado / encarregado de dados | `[PREENCHER]` | se há risco ou dano relevante e o texto dos avisos |

## Gravidade

| Nível | Quando | Agir em (proposta, o dono confirma) |
|---|---|---|
| SEV1 | dado de uma organização visto por outra; segredo de produção vazado; perda de dados; sistema fora em horário de casa aberta | já |
| SEV2 | uma conta ou organização comprometida; lentidão ou erro que impede parte do trabalho | 1 h |
| SEV3 | suspeita sem sinal de acesso; falha com contorno | próximo dia útil |

Na dúvida, trate como o nível de cima.

## Primeiros 15 minutos

1. **Anote a hora em que você soube** (com fuso). O prazo da ANPD conta do conhecimento de que dados pessoais foram afetados.
2. Abra o registro (modelo no fim) no local privado. Uma pessoa executa, outra anota.
3. Classifique e chame quem decide.
4. Guarde os logs primeiro: no Railway duram 7 dias no plano Hobby e 30 no Pro ([fonte](https://docs.railway.com/observability/logs)).
5. Contenha pelo cenário abaixo. Conter vem antes de entender a causa.
6. Não apague nada, não edite migração, não restaure por cima do banco vivo.

## Comandos de contenção

**Abrir o console.** Em uso normal ele fica DESLIGADO: sem `OPERATOR_DB_PASSWORD` o papel `flow4tech_operador` não tem login. Para abrir: gere a senha no cofre (mínimo de 24 caracteres), ponha a variável no serviço da API e faça um deploy da MESMA versão; o pre-deploy deve dizer `role flow4tech_operador has LOGIN and the configured password`. Isso não desloga ninguém nem muda a senha da aplicação, mas leva o tempo de um deploy (não medido no Railway): comece por aqui assim que suspeitar. Terminou o incidente, feche (em "Voltar ao normal").

Sessão interativa no contêiner, com a credencial digitada (ela não aparece na tela nem no histórico):

```
railway ssh -s flow4tech-api -e <staging|production>
bash
read -rsp 'URL: ' OPERATOR_DATABASE_URL; export OPERATOR_DATABASE_URL     # cole postgres://flow4tech_operador:...
```

Todo comando leva `--operador <seu-nome>` e fica na auditoria (menos `verificar-auditoria`, que não deixa registro lá). No fim: `unset OPERATOR_DATABASE_URL; clear; exit`.

| Para | Comando |
|---|---|
| derrubar uma pessoa | `dotnet Flow4Tech.Api.dll operar revogar-sessoes --operador NOME --organizacao ID --conta ID` |
| desativar uma conta (não tem volta) | `dotnet Flow4Tech.Api.dll operar desativar-conta --operador NOME --organizacao ID --conta ID --motivo "TEXTO"` |
| derrubar uma organização | `dotnet Flow4Tech.Api.dll operar revogar-sessoes --operador NOME --organizacao ID` |
| derrubar todo mundo | `dotnet Flow4Tech.Api.dll operar revogar-sessoes --operador NOME --todas --confirmo REVOGAR-TODAS-AS-SESSOES` |
| bloquear uma organização | `dotnet Flow4Tech.Api.dll operar suspender-organizacao --operador NOME --organizacao ID --motivo "TEXTO"` |
| desbloquear | `dotnet Flow4Tech.Api.dll operar reativar-organizacao --operador NOME --organizacao ID` |
| conferir a auditoria | `dotnet Flow4Tech.Api.dll operar verificar-auditoria --operador NOME --organizacao ID` (ou `--todas`) |
| parar a API inteira | `railway down -s flow4tech-api -e <ambiente>` (remove o último deploy com sucesso; voltar: novo deploy) |

**Ordem: revogar e suspender PRIMEIRO, `railway down` por último.** O console roda dentro do contêiner da API: depois do `down` não há onde rodá-lo.
- **Precisa parar já** (dado vazando ou sumindo agora), ou o console está desligado e não dá para esperar o deploy: pare sem esperar o console. Com a API parada ninguém usa as sessões, mas elas continuam válidas e voltam a valer no próximo deploy.
- **Já está parada**: não há console até um novo deploy. Faça-o já com `OPERATOR_DB_PASSWORD`. Assim que ele subir, antes de avisar que voltou, rode `revogar-sessoes` e `suspender-organizacao`. Entre a API abrir e o comando terminar, as sessões antigas funcionam: suba só com a falha corrigida.
- **Rodar o console de outra máquina não é procedimento previsto**: [console-de-operacao.md](console-de-operacao.md) só descreve a execução no servidor. Não improvise levando a credencial para outro lugar.

O que a prática mostrou (ensaio no fim):
- **Revogar não impede entrar de novo.** Quem tem a senha volta na hora. Troque a senha, desative a conta ou suspenda a organização.
- `--conta` que não existe naquela organização: `account not found`, código 1, nada muda. `sessoes revogadas: 0 em 1` com código 0 = a conta existe e não tinha sessão viva.
- **`desativar-conta` não tem volta**: nenhum comando, rota ou tela reativa, e o e-mail dela não pode ser convidado de novo na mesma organização (lido no código, não ensaiado). Confira o id antes. Derruba as sessões, barra o login e cancela os convites pendentes que a conta criou (a saída diz quantos) e as recuperações de senha dela. Não desfaz o que ela já fez: contas criadas, perfis dados, convites aceitos, dados gravados.
- `desativar-conta` recusa o último dono ativo (código 1).
- Se `--todas` sair com código 1, as outras organizações foram feitas; repita o comando.
- `28P01` ao rodar o console = papel sem login ou senha errada: veja "Abrir o console".
- `railway ssh` e `railway down` não foram ensaiados por nós: pendente em staging.

## Evidências a guardar

Antes de mudar qualquer coisa no banco, se a contenção não esperar por isso:
1. Logs da API do período (`railway logs -s flow4tech-api -e <ambiente>`, copiados para o local privado). Têm rota, status e `X-Correlation-Id`; não têm corpo, endereço nem usuário.
2. Cópia do banco com a credencial do DONO: `pg_dump --format=custom --no-owner --file=incidente.dump "$MIGRATION_DATABASE_URL"` de uma máquina que alcance o banco; cifre com `age` e apague o arquivo aberto ([backup-e-restauracao.md](backup-e-restauracao.md), item C). Contém dados pessoais e hashes de senha.
3. Consultas (só leitura, credencial do dono, que ignora a RLS):

```sql
-- o que foi feito na organização
SELECT ocorrido_em, acao, resultado, usuario_id, sessao_id, objeto_tipo, objeto_id, antes, depois, correlation_id
  FROM auditoria_registros WHERE organizacao_id = '<ID>' AND ocorrido_em >= '<INICIO>' ORDER BY sequencia;
-- de onde entraram
SELECT id, conta_id, criada_em, ultima_atividade_em, ip, agente, revogada_em, revogada_motivo
  FROM sessoes WHERE organizacao_id = '<ID>' ORDER BY criada_em DESC;
-- quem operou pelo console
SELECT organizacao_id, ocorrido_em, acao, resultado, depois FROM auditoria_registros
 WHERE acao LIKE 'operacao:%' OR acao IN ('sessao:revogar-por-operador', 'conta:reemitir-credencial', 'conta:desativar-por-operador') ORDER BY ocorrido_em;
```

A auditoria registra mudanças e acessos negados, **não cada leitura**: ausência de registro não prova que ninguém viu o dado.

4. **Confira a cadeia da auditoria** DEPOIS da cópia do banco, porque o comando grava um pouco (a âncora e, se achar problema, um evento): `verificar-auditoria --operador NOME --todas`. Guarde a saída.
   - `ok (N registros)`, código 0: nada alterado que a cadeia consiga ver.
   - `VIOLATION <tipo> at sequence <n>`, código 1: registro alterado, removido, fora de ordem ou fim cortado. Trate como SEV1 e como acesso direto ao banco (cenário A); não use a auditoria como prova sem comparar com uma cópia anterior.
   - `FAILED to verify`, código 1: não verificou; rode de novo.
   - Limites: ninguém agenda essa conferência, então a primeira numa organização não tem âncora e não percebe um fim já cortado; quem reescreveu a tabela inteira recalculando os hashes só aparece contra uma cópia de fora do banco. Rode `--todas` sempre que abrir o console, para deixar âncora.

## Cenário A: credencial ou segredo vazado (SEV1)

1. Ache o segredo em [segredos.md](segredos.md) e siga a linha dele em modo **emergência** (sem janela com os dois valores).
2. Se o valor passou pelo Git, trocar vem primeiro; apagar do histórico não desfaz o vazamento.
3. Senha de banco: depois de trocar, derrube as conexões abertas (o comando está lá). Trocar a senha NÃO derruba quem já está conectado.
4. `AppKey`: troque SEM `AppKeyPrevious`, abra o console no mesmo deploy e rode `revogar-sessoes --todas`. Só a troca não desloga ninguém.
5. `OPERATOR_DB_PASSWORD`: apague a variável e faça deploy; o migrador tira o login e encerra as sessões abertas do papel, quando pode ([segredos.md](segredos.md)).
6. Procure uso indevido desde a data do vazamento e confira a cadeia da auditoria (Evidências). Credencial do banco vazada com acesso possível de fora = trate como cenário C.

## Cenário B: conta de cliente comprometida (SEV2)

1. `revogar-sessoes ... --conta ID`. Com o console desligado, a redefinição de acesso ou a troca de senha (abaixo) já derrubam as sessões sem ele.
2. Feche a porta, conforme a conta:
   - **Conta que o invasor criou, ou de quem já saiu**: `desativar-conta`. Não use na conta de quem continua trabalhando: não há como reativar.
   - **Operacional** (garçom, caixa): o dono da organização usa a redefinição de acesso (`POST /contas/{id}/redefinir-acesso`). A senha antiga morre na hora e sai uma credencial nova, uma vez.
   - **Com e-mail, e a pessoa ainda entra**: ela troca a própria senha. As outras sessões dela caem.
   - **Dono que perdeu o acesso** (o invasor trocou a senha): **não há como devolver a conta a ele hoje** (em decisão com o dono do produto). `reemitir-credencial` recusa conta já usada, nenhum e-mail de recuperação é enviado e `desativar-conta` recusa o último dono ativo. Suspenda a organização e chame quem desenvolve. Se houver OUTRO dono ativo de confiança, `desativar-conta` na conta tomada tira o invasor e a casa segue com o outro dono.
3. Se o invasor agiu como dono ou gerente: `suspender-organizacao` até limpar. Rode `verificar-auditoria --organizacao ID` e, pela auditoria da conta (Evidências), revise perfis, contas novas (desative as que ele criou), convites, descontos, estornos e exportações. Suspender não cancela convites pendentes; `desativar-conta` cancela só os criados por aquela conta.
4. `reativar-organizacao`. Sessões ainda no prazo voltam a valer: rode `revogar-sessoes --organizacao` ANTES de reativar.

## Cenário C: suspeita de vazamento entre organizações (SEV1)

1. Peça ao denunciante: tela, hora, usuário e, se possível, o `X-Correlation-Id`. Não peça que ele repita o acesso.
2. Confirmado ou provável, nesta ordem:
   1. copie os logs da API (Evidências, item 1);
   2. `revogar-sessoes ... --todas --confirmo REVOGAR-TODAS-AS-SESSOES`;
   3. `suspender-organizacao` nas envolvidas;
   4. **pare a API** (`railway down`). Os passos 2 e 3 não fecham a falha: quem tem senha entra de novo, e as outras organizações seguem expostas.

   Se o vazamento está acontecendo agora, ou se o console está desligado, vá direto ao `down` e faça 2 e 3 quando a API voltar.
3. Guarde o resto das evidências (banco). A conferência da cadeia fica para quando houver console.
4. Reproduza em cópia local com dados inventados, nunca em produção. Testes: `dotnet test backend/tests/Isolation/Flow4Tech.Isolation.Tests.csproj` e `DoisTenantsEndpointsTests`.
5. Corrija, com teste que falha antes. Suba a versão corrigida; rode `revogar-sessoes --todas` se não rodou antes de parar; confira; só então `reativar-organizacao` e avise que voltou.
6. Liste quem viu o quê, de quem e quando. Avise TODAS as organizações afetadas (as que viram e as que foram vistas) e siga "Avisos".

## Cenário D: sistema fora do ar (SEV1 com a casa aberta)

1. `curl -i https://<api>/health/live` (processo) e `/health/ready` (banco). Sem resposta em `live`: processo ou provedor; se o processo saiu com código 2 e o log diz `startup: invalid token configuration`, a chave está ausente ou curta ([segredos.md](segredos.md), `AppKey`). `ready` 503: banco ou senha do banco.
2. **`ready` 200 não garante que está tudo bem**: com a senha do banco trocada ele continuou 200 enquanto parte das chamadas dava 500 (causa provável em [segredos.md](segredos.md), `APP_DB_PASSWORD`). Faça um login de verdade.
3. Veja o status do provedor e o último deploy. Começou com um deploy: volte a versão ([deploy.md](deploy.md), "Rollback"). **O rollback do Railway também restaura as variáveis antigas**, inclusive um segredo já trocado.
4. `28P01 password authentication failed` no log: [segredos.md](segredos.md), `APP_DB_PASSWORD`.
5. **Lento, travando ou com erro em lançamento, sem queda**: pergunte se alguém está importando estoque ou reconstruindo relatórios (ver "Não faça durante o serviço").
6. Avise as casas: o app do salão guarda lançamentos no aparelho ([guia sem internet](../guias/sem-internet.md)); não limpar o navegador nem sair da conta.
7. Provedor fora por muito tempo: [outra-nuvem.md](outra-nuvem.md) sobe o sistema em outro lugar, **mas parte de uma cópia do banco, que hoje não existe**.

### Não faça durante o serviço

**Não importe estoque nem reconstrua relatórios com a casa aberta** (F4-0268, em aberto). A importação de uma planilha grande segura os lançamentos da casa (cerca de 22 s vistos com 2.000 insumos novos), pode falhar por impasse e pode deixar saldo errado. A reconstrução atrasa os eventos dos relatórios enquanto roda.

## Cenário E: perda de dados (SEV1)

1. Pare a escrita, conforme a causa:
   - **Falha ou engano, ou dado ainda sumindo**: `railway down` já. Não passe pelo console antes: ele também grava no banco, e aqui cada escrita conta.
   - **Alguém está apagando com uma conta** e o banco responde: com o console já aberto, `revogar-sessoes` e `suspender-organizacao` na organização (segundos), depois `railway down`. Com ele desligado, `railway down` já: não faça deploy só para abri-lo.

   Não rode migração, `DROP` nem "limpeza". Um novo deploy roda o migrador: não suba nada antes de copiar o que restou.
2. Descubra o que sumiu: volume inteiro, tabelas ou linhas.
3. Opções, hoje:
   - **Linhas alteradas por engano e banco vivo**: reconstrua pela auditoria (`antes`/`depois`), que é parcial, e corrija pelo fluxo normal do produto. Antes de confiar nela, copie o banco e rode `verificar-auditoria`.
   - **Existe um dump manual antigo**: restaure em um banco NOVO e copie o que falta ([backup-e-restauracao.md](backup-e-restauracao.md), itens B e C).
   - **Volume perdido e sem dump: não há recuperação.** Abra chamado no provedor sem prometer nada. Restam planilhas de importação, relatórios exportados, XML de notas com os fornecedores e lançamentos ainda na fila dos aparelhos.
4. Diga a verdade ao cliente: o que se perdeu, de que período e o que ele precisa redigitar.
5. Dado pessoal perdido também é incidente (disponibilidade): siga "Avisos".

Quando o F4-0098 for ativado e uma cópia real for restaurada, reescreva este cenário.

## Voltar ao normal

Causa corrigida e testada; segredo trocado e conferido; `/health/ready` com o `commit` esperado; login real em duas organizações; `verificar-auditoria --todas` com código 0; `reativar-organizacao` de quem foi suspenso; **console fechado** (apague `OPERATOR_DB_PASSWORD`, faça deploy e confira no pre-deploy `login of role flow4tech_operador REMOVED`); vigiar os logs por 24 h; dono autoriza o encerramento.

## Avisos: clientes e ANPD

Papéis (a confirmar com o advogado): para os dados dos clientes do restaurante, **o restaurante é o controlador e nós somos o operador**; para os dados das contas de quem usa o sistema, podemos ser controlador.

| Situação | Quem avisa | Prazo | Fonte |
|---|---|---|---|
| somos operador | nós avisamos o restaurante, com tudo o que ele precisa para comunicar | sem demora injustificada; meta interna 24 h (proposta) | [ANPD, pergunta 6](https://www.gov.br/anpd/pt-br/canais_atendimento/agente-de-tratamento/comunicado-de-incidente-de-seguranca-cis) |
| controlador, com risco ou dano relevante | controlador avisa a ANPD **e** os titulares | **3 dias úteis** do conhecimento de que dados pessoais foram afetados | LGPD art. 48; Resolução CD/ANPD 15/2024, arts. 6º e 9º |
| controlador de pequeno porte | idem | em dobro (6 dias úteis), se enquadrado | Res. 15/2024, arts. 6º §8º e 9º §6º; Res. 2/2022, arts. 2º, 3º e 14 |
| faltam dados no aviso à ANPD | complementar com justificativa | 20 dias úteis da comunicação | Res. 15/2024, art. 6º §3º |
| declaração de que os titulares foram avisados | controlador, no mesmo processo | 3 dias úteis após o fim do prazo de aviso | Res. 15/2024, art. 9º §4º |

- **Há risco ou dano relevante** (art. 5º) quando o caso pode afetar significativamente direitos do titular E envolve ao menos um: dado sensível; criança, adolescente ou idoso; dado financeiro; **dado de autenticação** (login, token, senha); sigilo legal ou profissional; larga escala.
- **Trabalhe com 3 dias úteis.** O prazo em dobro depende de enquadramento que o advogado confirma.
- **Como avisar a ANPD**: peticionamento no SEI!ANPD, processo "ANPD – Comunicados de Incidentes à Agência Nacional de Proteção de Dados", formulário preliminar ou completo, pelo encarregado ou representante com documento que prove o vínculo. Crie o acesso ANTES de precisar.
- **Registro obrigatório por 5 anos**, mesmo do que não foi comunicado, com o motivo (art. 10).

Textos oficiais: [LGPD](https://www.planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/l13709.htm) · [Resolução 15/2024](https://bibliotecadigital.mj.gov.br/bitstream/1/12879/2/RES_ANPD_2024_15.html) · [Resolução 2/2022](https://www.gov.br/anpd/pt-br/acesso-a-informacao/institucional/atos-normativos/regulamentacoes_anpd/resolucao-cd-anpd-no-2-de-27-de-janeiro-de-2022). Conferidos em 2026-12-20.

### Texto: aviso ao restaurante

> Em `[data e hora]` identificamos `[o que aconteceu, uma frase]`. Dados afetados: `[tipos]`, de cerca de `[número]` pessoas, entre `[início]` e `[fim]`. Já fizemos: `[contenção]`. Ainda não sabemos: `[lacunas]`. O que você precisa fazer agora: `[ação]`. Como responsável por esses dados, pode ser sua a obrigação de avisar a ANPD e as pessoas em 3 dias úteis; enviamos em anexo as informações para isso. Próxima notícia até `[hora]`. Contato: `[PREENCHER]`.

### Texto: aviso à pessoa afetada

> Olá. Em `[data em que soubemos]` descobrimos um incidente com dados seus: `[natureza e tipos de dados]`. O que pode acontecer: `[riscos]`. Como os dados eram protegidos: `[medidas]`. O que fizemos e vamos fazer: `[medidas]`. O que recomendamos: `[trocar a senha, desconfiar de contatos]`. `[Se passou do prazo: motivo da demora.]` Dúvidas: `[PREENCHER: contato e encarregado]`.

### Texto: sistema fora do ar

> O sistema está com problema desde `[hora]`. Continue lançando pelo aparelho do salão; não saia da conta nem limpe o navegador. Próxima notícia às `[hora]`.

## Depois: revisão em até 5 dias úteis (proposta)

Sem caça a culpado. Uma página: linha do tempo; causa; como soubemos e por que não antes; o que funcionou; o que faltou neste plano; ações com dono, prazo e ticket `F4-NNNN`. O ticket no repositório público não leva dado do cliente nem a falha antes de corrigida.

## Modelo de registro (guardar 5 anos, fora do repositório)

```
Incidente nº / gravidade / quem conduz
Soubemos em (data, hora, fuso) e por quem            Ocorreu em
O que aconteceu                                       Causa
Organizações afetadas                                 Titulares: quantos, crianças/adolescentes/idosos
Dados afetados (natureza e categoria)                 Risco e possíveis danos
Contenção: hora | comando | quem | resultado
Correção e mitigação
Comunicado a (restaurante, ANPD, titulares): quando, como, texto, nº do processo
Não comunicado: motivo                                Evidências: onde estão
```

## Ensaios

| Data | Onde | O quê | Resultado |
|---|---|---|---|
| 2026-12-20 | local, contêineres descartáveis, dados inventados | revogação por conta, organização e todas; suspensão e reativação; console interativo; redefinição de acesso | funcionou; detalhes abaixo |
| 2026-12-20, após o F4-0267 | local, contêineres descartáveis, dados inventados | desativar conta, conferir a auditoria, conta inexistente, console fechado e reaberto pelo migrador | funcionou; segunda tabela abaixo |
| pendente | staging | `railway ssh`, `railway down`, console e troca de segredo | **espera o ok do dono** |

Primeiro ensaio, 2026-12-20 (imagem do commit `15231eb3`, ANTES do F4-0267, PostgreSQL 17, duas organizações). Fica como histórico: a linha de conta inexistente já não vale.

| Comando (`dotnet Flow4Tech.Api.dll operar ...`) | Saída e código | Tempo | Efeito visto pela API |
|---|---|---|---|
| `revogar-sessoes --operador ensaio --organizacao A --conta GARCOM` | `sessoes revogadas: 1 em 1 organizacao(oes)`, 0 | 1,3 s | garçom 401 (chamada e renovação), 1,3 s após iniciar o comando; dono A e B seguem 200; garçom entrou de novo com a mesma senha |
| `revogar-sessoes --operador ensaio --organizacao A` | `2 em 1`, 0 | 1,4 s | A 401, B 200 |
| `revogar-sessoes --operador ensaio --todas` (sem confirmar) | recusado, 2 | 0,5 s | nada mudou |
| `... --todas --confirmo REVOGAR-TODAS-AS-SESSOES` | `1 em 2`, 0 | 1,4 s | B 401 |
| `revogar-sessoes` com organização inexistente / conta inexistente | `organization not found`, 1 / `0 em 1`, 0 | 1,4 s / 1,3 s | nada |
| `suspender-organizacao --operador ensaio --organizacao A --motivo "ensaio de incidente"` | `organizacao suspensa`, 0 | 1,8 s | chamada, login e renovação de A 401; B 200 |
| `reativar-organizacao --operador ensaio --organizacao A` | `organizacao reativada`, 0 | 2,0 s | o MESMO token de antes voltou a valer |
| `reemitir-credencial` no dono já usado | recusado, 1 | 1,3 s | nada |

No terminal interativo com `read -rsp` a credencial não apareceu na tela. Trocar a própria senha derrubou a outra sessão do dono; a redefinição de acesso derrubou a sessão e a senha antiga do garçom. As três consultas de "Evidências" e o `pg_dump` rodaram como escritos em outro banco descartável (sem sessões nem operações do console: ali só a primeira trouxe linhas). Não ensaiado: cifrar e restaurar esse dump, retirada de perfis, avisos e SEI!ANPD.

Segundo ensaio, 2026-12-20 (imagem do commit `c7dee9d4`, com o F4-0267; mesmo ambiente; máquina dividida com outros trabalhos):

| Comando (`dotnet Flow4Tech.Api.dll operar ...`) | Saída e código | Tempo | Efeito visto |
|---|---|---|---|
| `desativar-conta --operador ensaio --organizacao A --conta GARCOM --motivo "ensaio de incidente"` | `conta desativada ... sessoes encerradas: 1`, 0 | 2,1 s | chamada, renovação e login do garçom 401, 2,1 s após iniciar o comando; donos A e B 200; `redefinir-acesso` nela: 404 |
| o mesmo, de novo / conta inexistente / sem motivo | `ja estava inativa`, 0 / `account not found`, 1 / recusado, 2 | 1,7 / 1,8 / 0,9 s | nada |
| `desativar-conta` no único dono | `refused: ... last active owner`, 1 | 1,9 s | dono segue 200; recusa auditada (`UltimoDono`) |
| `desativar-conta` em conta com convite pendente | `convites pendentes ... revogados: 1`, 0 | 1,6 s | convite dela cancelado; o de outra conta, não (a autoria do convite foi ajustada direto no banco) |
| `revogar-sessoes` com conta inexistente / conta sem sessão | `account not found`, 1 / `0 em 1`, 0 | 1,6 / 1,5 s | nada |
| `verificar-auditoria --organizacao A` / `--todas` | `ok (34 registros)`, 0 / uma linha `ok` por organização, 0 | 1,5 / 2,4 s | gravou 1 âncora por organização |
| `verificar-auditoria --todas` com um registro de A alterado direto no banco | `VIOLATION Altered at sequence 2`, B `ok`, 1 | 1,4 s | usuários seguem 200 |

Fechar e reabrir o console pelo migrador: tabela em [segredos.md](segredos.md). A terceira consulta de "Evidências" trouxe as desativações, a recusa e as revogações.

**Não reensaiado depois do F4-0267**: revogação com sessão viva por conta, organização e todas; suspensão e reativação com usuários; console interativo com `read -rsp`; `redefinir-acesso` em conta ativa; `pg_dump`. **Nunca ensaiado**: desativar a conta tomada de um dono havendo outro dono; `REMOVED` quando a credencial do dono não tem direito sobre o papel; abrir o console no meio de um incidente no Railway.
