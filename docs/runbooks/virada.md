# Roteiro de virada e reversão (F4-0256)

Para quem opera a troca do sistema antigo pelo novo na casa piloto (cliente 4). **Estado: ensaiado só em máquina local, com dado sintético (seção 10). O ensaio em staging NÃO foi feito; nenhum tempo daqui vale como medida de staging ou de produção.** Tudo que depende do dono está em `[A PREENCHER: ...]`: não complete por palpite.

Este roteiro **liga** os runbooks que já existem, não os repete: [migracao](migracao.md) (extrair, carregar, conferir), [backup-e-restauracao](backup-e-restauracao.md) (dump e restauração), [deploy](deploy.md) (migrações e saúde), [console-de-operacao](console-de-operacao.md) (suspender organização, revogar sessões), [outra-nuvem](outra-nuvem.md) (se a hospedagem mudar).

Convenções: **A** = hora de abertura da casa no D0. Dia = dia operacional da unidade (virada às 05:00 por padrão, confirme na configuração da unidade). Quem: **Dono**, **Operador** (quem roda os comandos, hoje o mantenedor), **Caixa**, **Gerente**. Pessoas e telefones na seção 1.

## 1. Em branco: só o dono preenche

| Item | Valor |
|---|---|
| Data do D0 (dia da virada) | `[A PREENCHER]` |
| Hora de abertura A | `[A PREENCHER]` |
| Dono (decide a volta) e substituto se o dono não atender em 15 min | `[A PREENCHER: nome e telefone]` / `[A PREENCHER]` |
| Operador (roda os comandos) e substituto | `[A PREENCHER]` / `[A PREENCHER]` |
| Gerente e caixa da virada | `[A PREENCHER]` |
| Exportação real do antigo (tenant 4): quem entrega, quando, como (dump ou acesso à cópia) | `[A PREENCHER]` (sem ela não há ensaio com dado real, nem conferência final) |
| Contagem física do estoque: data, quem conta, como o antigo recebe a contagem | `[A PREENCHER]` |
| Bucket do backup (F4-0098: chave `age`, bucket fora do Railway, segredos) | `[A PREENCHER]`: hoje a produção **não tem backup**; decisão do dono é a "opção C" até isso existir |
| Ensaio em staging deste roteiro (data, duração, desvios) | `[A PREENCHER]`: seção 10 só tem o ensaio local |
| **Taxa de serviço de 10%: como contar o total do dia no histórico importado** | **`[A PREENCHER: NÃO DECIDIDO]`**. Ver [migracao](migracao.md), "Decisão pendente do dono". A carga com dado real **espera** esta escolha. Este roteiro não assume nenhuma |
| Como colocar o antigo em somente leitura (acesso ao banco/hospedagem dele) | `[A PREENCHER: quem tem acesso]`; método proposto na seção 7 |
| Hospedagem do front e domínio (F4-0084) | `[A PREENCHER]` |
| Aprovações de fechamento das fases 2 e 3 (F4-0158, F4-0210) | `[A PREENCHER]` |

## 2. Regras que já valem (não negocie na hora)

1. **`pg_dump` manual antes do deploy da migração `0310`** (muda a chave primária de `pagamentos`, `vouchers`, `lancamentos_fiado`, `divisoes`, `rodadas`) e de qualquer migração de produção enquanto não houver backup automático. Comando e restauração: [backup-e-restauracao](backup-e-restauracao.md), "Restore procedures C". Guarde o arquivo fora da máquina de trabalho, cifrado, nunca no repositório.
2. **Nada de importação de estoque com a casa aberta** até a medição oficial do F4-0272 (ver `docs/agents/dados-e-tenant.md`). Saldos iniciais entram com a casa fechada (D-1 à noite).
3. **Produção não tem backup de banco.** Dump manual **antes da carga**, depois da carga e antes de abrir, e no fim de cada dia do piloto (passos D-1 a D+2).
4. O antigo **nunca** é alterado além de ficar somente leitura e, no fim, ser desligado. Nunca se aponta a ferramenta de migração para o banco de produção do antigo: só para cópia restaurada ([migracao](migracao.md), "Regras que não mudam").
5. Segredos só em variável de ambiente; nunca em mensagem, planilha ou comando colado em conversa.

## 3. Linha do tempo D-7 a D+3

Cada passo: **Quando · Ação · Quem · Como verificar · Se falhar**. Se um passo falhar e a saída não estiver aqui, **pare, anote em "Problemas do piloto" (seção 8) e chame o Dono**; não improvise no banco.

### D-7 a D-2: preparar

| Quando | Ação | Quem | Verificar | Se falhar |
|---|---|---|---|---|
| D-7 | Preencher a seção 1 (tudo que for do dono). | Dono | Nenhum `[A PREENCHER]` restante na data, nomes, estoque, bucket. A taxa de 10% pode continuar aberta **só** até a carga real (D-1). | Sem data e sem nomes não há virada: remarque. |
| D-7 | Ensaiar este roteiro inteiro em **staging** e registrar na seção 10 (tempos, desvios). | Operador + Dono | Seção 10 com data de staging e saída 0 do `conferir`. | Corrija a causa, repita. Não marque a data sem um ensaio verde em staging. |
| D-7 | `pg_dump` manual do banco de **produção do novo** (regra 1) e restauração de teste num banco local. | Operador | Dump restaura sem erro; passos "Checks after ANY restore" do runbook de backup. | Não faça deploy de nenhuma migração até o dump restaurar. |
| D-7 | Receber a exportação real do antigo e **restaurar em banco local** ([migracao](migracao.md) passos 1 e 2). | Dono entrega, Operador restaura | `SELECT inet_server_addr(), pg_postmaster_start_time()` na própria conexão confere com a máquina local; sem túnel aberto. | Sem exportação: pare a linha "dado real"; segue o treinamento. |
| D-5 | Extração **anonimizada** de ensaio e leitura de `pendencias.csv` ([migracao](migracao.md) passos 2 a 4). | Operador, Gerente resolve | Pendências com decisão (corrigir no antigo, digitar no novo ou abrir mão), cada uma com dono. | Pendência sem decisão em D-2: o item é digitado à mão no D0 ou fica fora; o Dono decide. |
| D-3 | Equipe treinada (guias por função) e **ensaio guiado em ambiente de teste**, com a lista de contas e funções pronta (`lista-equipe.csv`). | Gerente | Cada pessoa abriu, lançou, recebeu e fechou uma comanda de teste. | Pessoa sem treino não opera caixa no D0. |
| D-2 | **Congelar cadastros no antigo**: cardápio, preços, insumos e fornecedores não mudam mais lá. | Gerente | Aviso dado; nenhuma edição no antigo desde então. | Se mudou: refazer a extração em D-1 (é o plano normal; só avise). |

### D-1: noite, com a casa **fechada**

| Quando | Ação | Quem | Verificar | Se falhar |
|---|---|---|---|---|
| Após o fechamento | Fechar **todas** as comandas e o caixa no antigo; `estoque_reservado` zerado ([migracao](migracao.md), "Antes de virar"). | Gerente, Caixa | Sem comanda aberta e sem caixa aberto no antigo (a extração avisa em `pendencias.csv`). | Comanda aberta: feche ou cancele no antigo; não migre aberta. |
| Após o fechamento | **Contagem física do estoque** e lançamento da contagem no antigo `[A PREENCHER: como]`. | Dono, Gerente | Os saldos do antigo são os da contagem. | Sem contagem: **não** importe estoque; ele entra depois, à mão, com a casa fechada. |
| Em seguida | **Cópia final do antigo**: dump, restauração em banco local e anotar data e hora. | Operador | Restaurou; contagem de linhas igual à do dump. | Sem cópia verificada não se avança. |
| Em seguida | **Antigo em somente leitura** (seção 7). | Operador | Uma escrita de teste é recusada (`25006`); leitura funciona. | Não conseguiu: não vire; o risco é lançar nos dois sistemas. |
| Em seguida | **Extração real** ([migracao](migracao.md) passo 3), conferindo fuso e hora da virada impressos. Exige a decisão da **taxa de 10%** `[A PREENCHER]`. | Operador | Saída 0; `pendencias.csv` sem item novo. | Sem a decisão da taxa: **pare aqui**. |
| Em seguida (**antes de qualquer carga em produção**) | `pg_dump` do novo **antes da carga**, com a credencial dona ([backup-e-restauracao](backup-e-restauracao.md), "Restore procedures C"), guardado cifrado fora da máquina. É a volta do banco novo ao estado de antes da carga se ela sair errada (a carga não apaga: sem esse arquivo, corrigir carga errada é refazer à mão). | Operador | Arquivo gerado; `pg_restore --list` abre o arquivo; hora e tamanho anotados. | Sem dump **antes** não se carrega. |
| Em seguida | **Carga em produção, na ordem** ([migracao](migracao.md) passo 5): cardápio, estoque, fichas, equipe (manual), comissões, contas, histórico. Casa fechada: vale a regra 2. **A taxa de serviço de 10% continua NÃO decidida: sem a escolha do dono não há carga com dado real** (o histórico importado depende dela). | Operador | Cada planilha mostra a prévia antes de gravar. | Planilha recusada: corrija a causa, carregue de novo (não duplica). |
| Em seguida | **Conferir** ([migracao](migracao.md) passo 7). | Operador | **Saída 0** (diferença zero). Saída 1 ou 3: ver "Ler a conferência". | Divergência: não vire. Corrija a causa e repita. |
| Em seguida (**tem de passar antes de abrir**) | **Todo insumo usado numa ficha tem saldo conferido pela contagem física OU o controle de estoque desligado.** Lista dos insumos de ficha: tela **Estoque** (`/gestao/estoque`); `pendencias.csv` da extração mostra, na entidade `saldo`, os que vieram **sem saldo** (estoque negativo, sem custo médio, quantidade fora do limite). **Saldo zero no antigo não aparece em lugar nenhum**: confira na tela. Para cada um: (a) **contar**: tela **Estoque**, botão **Inventário**, **Nova contagem**; o estoquista lança a quantidade de cada insumo, **Enviar contagem**; quem aprova abre a contagem e usa **Aprovar e ajustar**; ou (b) **desligar o controle**: tela **Estoque**, abrir o insumo, desligar **Controlar o estoque deste insumo**, **Salvar**. | Gerente ou estoquista conta; Dono ou quem aprova inventário aprova | Em **Estoque**, cada insumo de ficha mostra o saldo contado ou "–" (controle desligado). Teste: lançar um de cada produto numa comanda de teste e cancelar. Nenhum produto com selo **Sem estoque** no **Cardápio** (`/salao/cardapio`). | **Sem tempo: desligue o controle desses insumos e conte depois** (a venda não para; o estoque desses insumos fica sem controle até a contagem). Nunca abra com insumo de ficha sem saldo e com o controle ligado: ver a causa abaixo. |
| Em seguida | **Digitar** as listas (equipe, métodos de pagamento, compras em aberto) e criar as contas com credencial temporária ([console-de-operacao](console-de-operacao.md)). | Gerente, Operador | Cada pessoa entra e troca a credencial. | Credencial perdida: reemitir (console). |
| Em seguida | Segundo `pg_dump` do novo, **depois da carga e antes de abrir** (regra 3). | Operador | Arquivo gerado e guardado fora da máquina. | Sem dump não se abre. |

### D0: a virada

| Quando | Ação | Quem | Verificar | Se falhar |
|---|---|---|---|---|
| A − 2 h | Saúde: `GET /health/ready` responde 200 com o `commit` esperado; login do dono; abrir caixa de teste e uma comanda de teste e **cancelar**. | Operador | Os três passos funcionam. | Não abra. Decida: corrigir ou **adiar o D0** (o antigo continua lendo e **voltar a escrevê-lo** é a seção 6, passo "Reabrir o antigo"). |
| A − 1 h | Equipe presente; cada um com a senha trocada; guia de "sem internet" à mão. | Gerente | Todos logados. | Quem não entra, não opera. |
| **A** | **Abertura no novo.** A primeira venda real só começa com o Dono presente. | Dono, Gerente | Primeira comanda recebida e fechada; aparece no relatório do dia. | Falha na primeira venda: critério de volta (seção 5), item "venda parada". |
| A até o fechamento | Operador de plantão; qualquer problema vai para a seção 8. | Operador | Tabela de problemas atualizada na hora. | — |
| A até o fechamento | **Produto aparece "Sem estoque" mas existe na cozinha**: não insista em lançar (o servidor recusa com 409). Avise o Gerente. Ele confere no **Cardápio** (`/salao/cardapio`): o selo **Sem estoque** é calculado pelo estoque (o selo **Acabou** é manual, botão **Voltou**). Depois, em **Estoque**, abre o insumo da ficha do produto e **desliga "Controlar o estoque deste insumo"** + **Salvar**: o produto volta na hora. Anote o pedido no papel até voltar e lance em seguida. A contagem fica para depois do serviço. | Caixa avisa, Gerente resolve | O selo some do produto e o lançamento passa. | Não achou o insumo: chame o Operador; registre na seção 8 (gravidade alto). |
| Fechamento | Fechar o caixa; conferir a diferença; **exportar as vendas do dia** (seção 6, passos 2 e 3) e guardar; `pg_dump` do novo. | Caixa, Operador | Total do arquivo = soma dos pagamentos = relatório do dia = dinheiro e Pix físicos. | Diferença que não se explica em 1 h: critério de volta, item "dinheiro". |

### D+1 e D+2: pilotar

| Quando | Ação | Quem | Verificar | Se falhar |
|---|---|---|---|---|
| Manhã | Revisar a seção 8 (problemas abertos) e decidir o que bloqueia o dia. | Dono, Operador | Nenhum problema crítico aberto. | Crítico aberto: critério de volta. |
| Fechamento | Mesma rotina do D0: caixa, exportação do dia, `pg_dump`. | Caixa, Operador | Fecha ao centavo. | Idem. |
| D+2 | Segunda `conferir` contra a cópia final do antigo (mesma extração). | Operador | Saída 0. | `a-mais-no-novo` esperado só nos cadastros criados no piloto; o resto é divergência. |

### D+3: decidir e desligar

| Quando | Ação | Quem | Verificar | Se falhar |
|---|---|---|---|---|
| Manhã | **Reunião de aprovação do piloto** com a seção 8 na mesa. | Dono | Aprovado se: nenhum problema crítico aberto, nenhuma diferença de caixa sem explicação, as 3 exportações fecharam ao centavo. `[A PREENCHER: o dono confirma ou muda estes critérios]` | Não aprovado: estenda o piloto (o antigo continua somente leitura) ou volte (seção 6). |
| Se aprovado | **Cópia final do antigo verificada**: dump final, restauração em banco local, `conferir` saída 0 contra ela. | Operador | Restaurou e conferiu. | Sem isto **não desliga**. |
| Se aprovado | Exportar **todo o piloto** (D0 a D+2) e guardar cifrado, como registro. | Operador | Totais batem com os relatórios. | — |
| **Ponto de não retorno** | **Desligar o antigo.** Só depois dos dois passos acima. `[A PREENCHER: quem desliga e onde]` | Dono | Antigo fora do ar. | — |
| Depois | **Descarte** ([migracao](migracao.md), "Descarte"): apagar a cópia restaurada, as pastas `extracao` e `conferencia`, o histórico do shell com URLs. Guardar o dump final cifrado `[A PREENCHER: por quanto tempo]`. | Operador | Nada de dado pessoal fora do dump cifrado. | — |

## 4. Ponto de não retorno

O ponto de não retorno é **o desligamento do antigo (D+3, depois da cópia final verificada)**. Antes dele dá para voltar. Depois dele não há para onde voltar: só consertar o novo.

O que a volta **não** cobre (o Dono precisa saber antes de decidir): a exportação traz **comandas e pagamentos**. Não traz o que o piloto fez no estoque, nas contas a pagar pagas, nas comissões e nas compras. Voltar significa digitar as vendas no antigo e **refazer a contagem do estoque** e relançar o que foi pago no novo `[A PREENCHER: o dono decide se aceita e quem refaz]`.

## 5. Critérios para voltar e quem decide

**Quem decide: o Dono**; sem resposta em 15 minutos, o substituto da seção 1. O Operador **recomenda**, não decide. A decisão e a hora vão para a seção 8.

Voltar quando **qualquer um** destes ocorrer (proposta; o Dono confirma na seção 1 e pode apertar, nunca relaxar sem registrar o motivo):

1. **Venda parada**: não se consegue abrir comanda, lançar ou receber por mais de 15 minutos em horário de movimento, sem contorno (a falta de internet tem guia próprio e não conta, se o guia funcionou).
2. **Dinheiro**: pagamento recebido que não aparece no sistema, ou diferença de caixa que não se explica em 1 hora, ou total do dia do arquivo exportado diferente do relatório do dia.
3. **Segurança**: acesso indevido a dado, sessão suspeita ou violação na cadeia de auditoria (`verificar-auditoria`). Parar as vendas, exportar e só então suspender a organização pelo console (passos 2 a 5 da seção 6).
4. **Problema crítico sem solução em 4 horas** (a meta de restauração do piloto).
5. **Dado de cadastro errado em quantidade** que impede vender (por exemplo, preços ou cardápio errados) e não se corrige em 1 hora.

Gravidade (usada na seção 8): **crítico** = para a venda ou erra dinheiro; **alto** = atrapalha, mas tem contorno; **médio** = incomoda, sem contorno; **baixo** = estético ou dúvida.

## 6. Como voltar

Estimativa de tempo: ver a seção 10. **A digitação das vendas no antigo não foi ensaiada** (depende do antigo e de uma pessoa digitando): não há tempo medido. Ensaie no staging digitando 20 linhas do arquivo no antigo, anote o tempo por linha e multiplique pelo número de linhas do arquivo do período.

**A ordem importa: parar as vendas, exportar, conferir, só então suspender.** A suspensão faz **toda** requisição e todo login da organização responderem 401 (nem o Dono entra): depois dela não há mais como exportar. Reativar (`reativar-organizacao`) desfaz, mas é um passo a mais.

1. **Decidir e registrar** (Dono): hora, motivo e critério na seção 8.
2. **Parar as vendas, sem suspender** (Gerente): avisar a equipe, por voz e no grupo, de que **ninguém lança, recebe ou estorna mais nada** até nova ordem; **fechar o caixa** (tela **Caixa**, `/salao/caixa`, fechar o turno) e conferir na tela **Comandas** que não há comanda aberta (se tiver, fechar ou cancelar agora).
3. **Exportar as vendas do período** (Operador). Não há tela: é uma chamada autenticada ao servidor, uma por arquivo e por intervalo (no máximo 31 dias e 50.000 linhas somadas; acima disso a rota responde 422 e **não corta**). Os arquivos saem **das tabelas de comandas, pagamentos, estornos e fiado**, não da fila de eventos: um evento atrasado ou travado não muda o arquivo.
   - **Antes do primeiro `GET`, anotar a hora UTC** (`date -u +%Y-%m-%dT%H:%M:%SZ`): é a marca do passo 6. Em seguida:
   - **Entrar**: `POST /login` com `{"email":"<email do Dono>","senha":"<senha>"}` (a senha é digitada na hora, nunca colada em conversa nem em arquivo). A resposta traz `accessToken`; o cookie de renovação vem no `Set-Cookie`. Com `curl`, use `-c cookies.txt` para guardar o cookie.
   - **O `accessToken` vale 5 minutos** (`Flow4Tech:Tokens:AccessMinutos`, padrão 5; `JwtEmissorDeTokens`). Passou disso e a rota responde 401: **entre de novo** com o mesmo `POST /login`, ou renove com `POST /refresh` mandando o cookie guardado e o cabeçalho de proteção (`-b cookies.txt -c cookies.txt -H "X-F4T-Csrf: 1"`; sem ele a resposta é 403). Se o login responder 428, a proteção pede captcha: repita com `captchaResposta`; 429 é bloqueio temporário (esperar o `Retry-After`).
   - `GET /relatorios/exportar-vendas?arquivo=pagamentos&de=AAAA-MM-DD&ate=AAAA-MM-DD`
   - `GET /relatorios/exportar-vendas?arquivo=comandas&de=AAAA-MM-DD&ate=AAAA-MM-DD`
   - Cabeçalho `Authorization: Bearer <accessToken>`; salvar o corpo como `.csv` (UTF-8 com marca de ordem, separador `;`, vírgula decimal; abre no Excel). O dia é o **dia operacional** (virada às 05:00 por padrão), não o de calendário; se a virada ou o fuso mudou dentro do período, cada linha cai pela regra que valia naquela hora.
   - Precisa de `relatorio:exportar` e `relatorio:ver-vendas` (o Dono tem as duas). Cada exportação é registrada na auditoria.
   - Anotar, para cada arquivo, o número de linhas e `shasum -a 256`.
4. **Conferir o arquivo antes de digitar**: a linha **Liquido** do arquivo de pagamentos = relatório "vendas do dia" do mesmo dia (aplicado menos estornado); a linha **Total** do arquivo de comandas = soma dos totais das comandas fechadas. Se não bater, **não digite**: chame o Operador. (Se o relatório do dia estiver defasado por evento travado, é ele que está errado, não o arquivo: veja o log técnico `outbox.event-parked`.)
5. **Suspender a organização** (Operador): `suspender-organizacao` ([console-de-operacao](console-de-operacao.md)). Daqui em diante ninguém vende no novo e nada é apagado. *Não ensaiado localmente.*
6. **Provar que nada foi vendido depois da exportação** (Operador). Um recebimento feito entre a marca do passo 3 e a suspensão não está nos arquivos. Com a credencial dona e **uma transação**, rodar (a organização vai nos dois lugares: a credencial dona pode ignorar a RLS), trocando `<org>` e `<marca>` (a hora UTC anotada no passo 3):
   ```sql
   BEGIN;
   SELECT set_config('app.organizacao_id', '<org>', true);
   SELECT 'controle: todas as comandas' AS o_que, count(*) FROM comandas WHERE organizacao_id = '<org>'
   UNION ALL SELECT 'pagamentos', count(*) FROM pagamentos WHERE organizacao_id = '<org>' AND registrado_em > '<marca>'
   UNION ALL SELECT 'estornos', count(*) FROM estornos_pagamento WHERE organizacao_id = '<org>' AND registrado_em > '<marca>'
   UNION ALL SELECT 'fiado', count(*) FROM lancamentos_fiado WHERE organizacao_id = '<org>' AND tipo = 'recebimento' AND registrado_em > '<marca>'
   UNION ALL SELECT 'comandas', count(*) FROM comandas WHERE organizacao_id = '<org>' AND COALESCE(fechada_em, aberta_em) > '<marca>';
   ROLLBACK;
   ```
   **O controle tem de ser maior que 0 e os outros quatro têm de ser 0.** Controle 0 quer dizer organização errada: a consulta não olhou nada, e os outros zeros não provam coisa alguma; corrija `<org>` e rode de novo. Se algum dos quatro for maior que zero, houve venda depois da marca: `reativar-organizacao`, repetir os passos 2 a 4 (o arquivo novo substitui o velho) e suspender de novo.
7. **Reabrir o antigo** (Operador, seção 7): tirar o somente leitura e reiniciar o aplicativo antigo (conexões abertas só enxergam a mudança depois de reconectar).
8. **Digitar as vendas no antigo** (Gerente, Caixa): primeiro o arquivo de **pagamentos**. Cada linha é de um tipo: `pagamento` (um recebimento), `estorno` (desfaz parte de um pagamento; o método é o do pagamento estornado) e `recebimento-fiado` (dinheiro que um cliente pagou de uma venda fiada antiga, **sem comanda**; ver o aviso abaixo). A coluna Comanda é o número da comanda e a coluna "Comanda aberta no dia" separa números repetidos de dias diferentes. Depois confira as comandas **abertas** e **canceladas** no arquivo de comandas (as abertas ainda não têm dinheiro; devem ser lançadas de novo no antigo se a casa continuar funcionando; uma cancelada pode ter pagamento seguido de estorno). Descontos e taxa de serviço aparecem por comanda no arquivo de comandas (colunas Consumo, Desconto e Taxa de servico; a taxa está **depois** do desconto).
9. **Fechar e conferir** o total do período no antigo contra a linha Liquido do arquivo (e, à parte, contra "Total recebimentos de fiado").
10. **Estoque, contas e comissões**: seção 4 (não vêm no arquivo).

**Recebimento de fiado: o arquivo não diz de quem é a dívida.** A linha `recebimento-fiado` traz data, método, valor e operador, e **de propósito não traz nome, telefone nem documento do cliente** (dado pessoal). Se o antigo exige o cliente para baixar uma dívida, quem digita **não tem como descobrir pelo arquivo**: a pergunta ao Dono é se a baixa pode ser feita sem cliente, ou se ele autoriza incluir o cliente no arquivo (decisão dele; não incluímos por conta própria). Enquanto isso, o valor entra no caixa do dia e a baixa da dívida é feita à mão olhando a ficha do cliente no novo, na tela **Clientes** (`/gestao/clientes`). `[A PREENCHER: o dono decide]`

O que o arquivo **não** tem, de propósito: telefone, documento ou nome de cliente, e o motivo escrito do estorno (texto livre que pode citar pessoas). Ficam: número da comanda, dia operacional, horários em UTC, método, valores (com vírgula), gorjeta, troco e o nome de quem atendeu e de quem recebeu (equipe).

Como ler o arquivo de pagamentos: cada pagamento, estorno ou recebimento cai no **dia em que aconteceu** (um estorno de ontem é de hoje), igual ao relatório. Uma comanda que abriu antes da virada do dia e foi paga em parte antes e em parte depois tem os pagamentos em **dias diferentes**; a comanda fica no arquivo de comandas do dia em que fechou. As linhas `Liquido por metodo` ajudam a lançar por método. Os totais são a soma das linhas acima delas; "Liquido" **não** inclui os recebimentos de fiado, que têm linhas de total próprias.

## 7. O antigo somente leitura durante o piloto

Objetivo: conferir o passado sem lançar em dobro. **Proposta, depende de quem tem acesso ao banco do antigo `[A PREENCHER]`** e do dono aceitar que o antigo mostre erro ao tentar gravar.

- **Ligar**: no banco do antigo, `ALTER DATABASE <banco> SET default_transaction_read_only = on;` e depois **encerrar as conexões abertas** do aplicativo antigo (`pg_terminate_backend` das sessões do banco, ou reiniciar o aplicativo): a configuração só vale para conexões **novas**. Verificar: uma escrita é recusada (`SQLSTATE 25006`) e a leitura funciona.
- **Desligar (reabrir, na volta)**: `ALTER DATABASE <banco> RESET default_transaction_read_only;` e **reiniciar o aplicativo antigo** pelo mesmo motivo. Verificar: uma escrita passa.
- Ensaiado só num banco sintético local (seção 10). **Não sabemos** como o aplicativo antigo reage a uma gravação recusada (tela de erro, fila, repetição): ver no ensaio de staging. Se o antigo não ficar utilizável para consulta assim, a alternativa é uma credencial de leitura para a equipe e a troca do endereço, a combinar `[A PREENCHER]`.
- Quem precisa **consultar** o antigo no piloto o faz só olhando. Qualquer lançamento no antigo durante o piloto é um problema da seção 8.

## 8. Problemas do piloto

Preencher na hora, uma linha por problema. Gravidade: seção 5. "Solução" é o que resolveu ou o contorno; "Aprovação" é do Dono no D+3.

| # | Data e hora | Quem achou | O que aconteceu | Gravidade | Solução ou contorno | Quem resolveu e quando | Aberto ou fechado |
|---|---|---|---|---|---|---|---|
| 1 | | | | | | | |
| 2 | | | | | | | |
| 3 | | | | | | | |
| 4 | | | | | | | |
| 5 | | | | | | | |

Decisões registradas aqui também: a hora e o motivo de voltar, e a decisão de aprovar o piloto no D+3 (`[A PREENCHER]`).

## 9. Desligar o antigo

Só depois de: piloto aprovado pelo Dono; **cópia final do antigo verificada** (restaurada e `conferir` com saída 0); exportação de todo o piloto guardada. Antes disso o antigo fica **somente leitura** e **ligado**. Desligar é o ponto de não retorno (seção 4). O descarte dos dados pessoais de trabalho está em [migracao](migracao.md), "Descarte".

## 10. Ensaio local (sintético; staging ainda não)

**O que é**: ensaio em máquina de desenvolvimento, **dado 100% sintético**, PostgreSQL 17 em contêiner (Testcontainers), a API real em processo, o banco do antigo sintético do `backend/tools/Legado.Tests` e as rotas reais de importação e de venda. **Não é staging**: sem Railway, sem rede, sem o aplicativo antigo, sem pessoas. Os tempos servem para achar passo quebrado e ordem de grandeza, não para prometer duração na virada.

**Data**: 2026-12-20, máquina de desenvolvimento compartilhada, uma execução completa verde (precedida de duas que falharam por defeitos do próprio script de ensaio, ver desvios). Duração do ensaio todo: cerca de 9 s de relógio, incluindo subir os bancos. **O ensaio completo foi feito com a primeira versão da exportação.** Depois, a exportação foi reescrita para ler as tabelas (desvio 6); o código de extração, carga e conferência não mudou, e por isso as linhas deles **não foram repetidas**; as linhas de exportação foram **medidas de novo** (tabela abaixo) e o fechamento ao centavo foi provado por testes automatizados contra o banco real.

| Passo (seção) | Medido | Observação |
|---|---|---|
| Backup `pg_dump` do novo (vazio e com dados: 14 comandas, 16 pagamentos, ~570 KB) | 0,21 s e 0,23 s | via `docker exec`; produção real terá volume e rede muito maiores |
| Restaurar o dump num banco novo e contar | 0,56 s | `pg_restore --exit-on-error`; 14 comandas e 16 pagamentos de volta |
| Antigo para somente leitura (ligar) | < 0,1 s | **a conexão já aberta ainda gravou**; depois de encerrar as conexões a escrita foi recusada (`25006`) |
| Antigo reabrir (desligar) | < 0,1 s | com conexões encerradas e pool limpo; sem isso a conexão antiga continuou recusando |
| Extração do antigo sintético | 0,19 s | saída 0 |
| Carga: cardápio (15 linhas) / estoque (28) / fichas (6) / equipe manual / comissões (5) / contas (4) / histórico (33) | 0,66 / 0,25 / 0,16 / 0,18 / 0,09 / 0,12 / 0,15 s | todas aceitas (201 ou 200) |
| Conferência | 0,08 s | saída 0, diferença zero |
| Vendas pelas rotas reais: 14 comandas (12 fechadas, 1 cancelada, 1 aberta; descontos, divisão em 2 métodos com gorjeta, 1 estorno parcial) | 2,77 s | |
| Exportação do dia (primeira versão, lia a fila de eventos; **substituída**) | 0,06 s / 0,04 s | descartada: ver o desvio 6 |
| Exportação atual (lê as tabelas), mês cheio sintético: 6.000 comandas, 6.000 pagamentos e 1.200 estornos em 7 dias | 0,14 s (pagamentos) / 0,18 s (comandas) | arquivos de 628 KB e 561 KB; a versão anterior levava **24 s** com 6.000 pagamentos e mais de 100 s com 43.000 |
| Exportação atual, 40.000 comandas, 40.000 pagamentos e 8.000 estornos em 7 dias (perto do limite de 50.000) | 0,35 s (pagamentos) / 0,53 s (comandas) | arquivos de 4,2 MB e 3,8 MB; mesma máquina de desenvolvimento, banco local |
| Comandos no banco por exportação (dois arquivos) | 80, com 3 comandas ou com 603 | não cresce com as linhas (teste `The_number_of_commands_of_an_export_does_not_grow_with_its_rows`); a hora do dia e a virada são lidas uma vez por pedido |
| **Fecha ao centavo** (dado das rotas reais, **exportação da primeira versão**; a versão atual tem testes próprios, ver o desvio 6) | Pagamentos: aplicado 355,21; estorno 1,00; líquido 354,21; gorjeta 8,00. Comandas fechadas: total 355,21 (consumo 328,60, desconto 5,68, taxa 32,29). Relatório do dia (`vendas-do-dia`): aplicado 35521, estornado 100, líquido 35421, gorjeta 800 centavos | iguais |

**Não ensaiado localmente** (não há tempo inventado): digitar as vendas no antigo; migrações pelo migrador de deploy (o ensaio usou o aplicador de migrações dos testes); `suspender-organizacao` e `verificar-auditoria` (têm testes próprios, não entraram neste ensaio); login por credencial temporária e troca de senha; o antigo de verdade (somente leitura e reabrir, e como ele reage a escrita recusada); hospedagem Railway e Vercel; backup para bucket cifrado; pessoas e treinamento; contagem física do estoque.

**Desvios e achados do ensaio**:
1. Escrever no antigo logo depois de ligar o somente leitura **foi aceito** pela conexão que já estava aberta (pool). É exatamente o risco de lançar em dobro. Por isso os passos de ligar e desligar mandam **encerrar as conexões**.
2. A recusa `produto-inativo` (409) tem causa conhecida, a regra de estoque do F4-0204 (`DisponibilidadeDosProdutos`): depois que um insumo teve movimento na unidade e o saldo não cobre **uma porção** da ficha, o produto fica "Sem estoque" e a venda é recusada. No sintético, o Pudim leva 0,125 de manteiga e o saldo importado era exatamente 0,125: vendeu uma vez e parou. **Risco real na virada, provado em teste** (`DisponibilidadeNaViradaEndpointsTests`): (a) insumo com saldo de **exatamente uma porção**: a primeira venda reserva, o produto é marcado na hora e a segunda é recusada; (b) insumo **sem saldo** (pendência da extração, saldo zero ou nunca lançado) conta como "nunca movimentado": logo após a carga nada é marcado e a reserva da venda também não o marca; **no fechamento da primeira comanda** a baixa cria o primeiro movimento, o saldo vai **abaixo de zero** (no teste, -2) e todo produto que usa o insumo passa a ser recusado, no meio do serviço. Contagem aprovada ou controle de estoque desligado no insumo devolvem o produto (provado). Por isso o passo de D-1 "todo insumo de ficha com saldo conferido ou controle desligado" é obrigatório.
3. As duas primeiras execuções do ensaio falharam por essa recusa (o script reusava os mesmos 6 produtos); a terceira, a relatada aqui, passou porque o script passou a tentar outro produto quando um é recusado.
4. O script do ensaio era um teste temporário e **não foi guardado no repositório**. Para refazer o ensaio, repetir os passos acima com `backend/tools/Legado.Tests` (banco antigo sintético: `AntigoSintetico`; carga: `NovoSistema.ImportarAsync`) e as chamadas de venda e exportação desta seção.
5. A exportação **tem tela** (F4-0290): em Relatórios, aba de vendas, o botão "Exportar vendas do período" (campos De e Até; sem datas vale o dia de hoje) baixa os dois arquivos, comandas e pagamentos. Só aparece para quem tem `relatorio:exportar` (e a rota exige também `relatorio:ver-vendas`). Período acima de um mês ou do limite de linhas é recusado com aviso, nunca cortado. O navegador pode pedir permissão para baixar vários arquivos: permitir. Quem não tem a permissão ainda precisa do Operador no momento da volta.

6. **A primeira versão da exportação lia a fila de eventos e a tabela de leitura dos relatórios** e foi reprovada em revisão: evento atrasado ou travado dava número de comanda e método em branco e "0 fechadas"; com a fila podada os pagamentos sumiriam sem aviso. **Foi reescrita para ler as tabelas** (comandas, itens, descontos, pagamentos, estornos, fiado) pelos contratos públicos dos módulos Comandas e Pagamentos. Provado: um teste com a fila e a leitura dos relatórios **apagadas** devolve os mesmos arquivos de antes; um teste misto fecha ao centavo contra as tabelas (estorno parcial, estorno em dia posterior e fora do período, dois métodos, troco, gorjeta, desconto, taxa, vale, venda fiada, conta dividida, comanda cancelada depois de paga, comanda aberta com pagamento, duas unidades). Não existe "reabrir comanda" no sistema (o domínio diz que está fora desta fatia): esse caso não pôde ser testado.
7. Antes da correção, 6.000 pagamentos levavam 24 s porque a hora do dia era lida das configurações uma vez por minuto distinto; agora é lida uma vez por pedido (mais uma por mudança de fuso ou virada dentro do período).

## 11. Perguntas que só o dono responde

Taxa de serviço de 10% (não decidida); data e hora do D0; nomes e substitutos; quem entrega a exportação real; contagem física do estoque; bucket e chave do backup; quem tem acesso para colocar o antigo em somente leitura e desligá-lo; aceitar que a volta não devolve estoque, contas pagas e comissões; critérios de volta e de aprovação (seções 3 e 5); por quanto tempo guardar o dump final cifrado.
