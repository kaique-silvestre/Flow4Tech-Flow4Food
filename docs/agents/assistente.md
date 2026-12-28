# Assistente de IA (módulo `Assistente`, S-12)

Arestas `Assistente -> Organizacao` e `Assistente -> Notificacoes`. Decisões: ADR-043.

- **Chave da casa** (F4-0372, migração 0990): `ChaveDoAssistente` é o único caminho que lê ou grava `assistente_chaves`. Use `SituacaoDaChave.Efetiva` para saber com o que a unidade ativa trabalha; null é "sem IA aqui".
- **A chave aberta** só existe entre `ICofreDeChaves.Abrir` e o `IProvedorDeIa`. Nunca em DTO, exceção, log ou auditoria: use `Final`.
- **Rotas** (`Api/AssistenteEndpoints.cs`, `/assistente/...`): sessão, `ia:configurar-chave` e `DenyDuringImpersonation`. Recusa do provedor é 422 com `codigo`; a frase para a pessoa fica no front (`features/assistente/dados.ts`).
- **Provedores** (F4-0378): `ProvedorAnthropic`, `ProvedorOpenAi` (Responses) e `ProvedorGoogle` (`generateContent`). OpenAI e Google guardam o que recebem se o corpo não disser `store: false`, e ficam calados enquanto o modelo pensa: `ProvedorPorEventos` manda os sinais de vida (`Batimento`) e desiste após `Silencio`. O raciocínio cifrado ou assinado do modelo volta intacto em `PassoAnterior`, só dentro da mesma pergunta; o passado vai como texto, e por isso trocar de provedor não quebra conversas.
- **Provedor novo**: implemente `IProvedorDeIa` (herde de `ProvedorPorEventos` se responder por SSE) com endereço constante e `TransporteDosProvedores`, ponha a fala dele em `ProvedoresDeIaTests` (o contrato de todos), registre em `AddAssistente`, ponha onde criar a chave em `ONDE_CRIAR` (`JanelaDaChave.tsx`). Leia a documentação atual do provedor antes e anote a data na classe.
- **Mudou o que é enviado?** Mude `AvisoDeEnvio.Texto` e suba `Versao`: cada casa aceita de novo.
- **Área `assistente`** nasce desligada na Control Tower. No app, mostre algo dela só com `ligadaComCerteza("assistente")`, para não piscar enquanto a resposta não chega.
- **Testes**: `AssistenteEndpointsTests` troca o `HttpMessageHandler` por `ProvedorSimulado`; nenhum teste chama provedor real. Na suíte de isolamento não há `ASSISTENTE_MASTER_KEY`, então testar e salvar respondem 409.
- **Tela**: `/gestao/agenda/assistente`, aba de Configurações (`AbasDeConfiguracoes`), sem item próprio no menu; a busca acha por "Horário de funcionamento" e "Assistente".

## Conversa (F4-0373, migração 1000)
- **De quem é**: da pessoa, na unidade. `ConversasDoAssistente` lê e apaga só com `DonoDaConversa` da sessão; a de outra pessoa responde 404 como uma que não existe, também para o dono. Permissão `ia:usar` e `DenyDuringImpersonation` em todas as rotas (`Api/ConversasDoAssistenteEndpoints.cs`).
- **Uma linha por pergunta e resposta** (`assistente_trocas`), gravada antes de chamar o provedor. Fechar a conexão é parar (`interrompida`); erro do provedor é `falhou` com o código; uma troca `andamento` com mais de 5 minutos é lida como interrompida.
- **SSE**: `inicio`, `texto`, `tela`, `fim`; comentário como batimento. No app, `features/assistente/conversas.ts` lê com `lerEventos`.
- **Ferramenta nova**: implemente `IFerramentaDoAssistente` com a permissão exigida. Ela nunca recebe organização, unidade nem pessoa como parâmetro; o `ExecutorDeFerramentas` decide a permissão e audita só o nome e o resultado (`ia:ferramenta-usar`), nunca o texto.
- **Telas que ele oferece**: `features/assistente/telas.ts` é a fonte única (fora do pacote do app). O servidor usa a cópia `conhecimento.gerado.json`, com as telas e os guias de `docs/guias`. Mudou tela ou guia? `ATUALIZAR_CONHECIMENTO=1 pnpm --filter @flow4tech/app test conhecimento`; cópia atrasada reprova no CI.
- **Texto do modelo e texto cadastrado são dados**: a tela mostra tudo como texto puro (nada de HTML, imagem, Markdown ou link), e só `abrir_tela` cria botão, com endereço do registro.
- **Prazo**: `assistente.retencao-dias` (padrão 90), escolhido na tela da chave; `RodadaDasConversas` apaga as vencidas a cada `Flow4Tech:Assistente:LimpezaSegundos` (3600; 0 desliga).
- **Recusa do modelo** vira `recusou`: não há troca automática para outro modelo, porque a casa escolheu e paga aquele.
- **App**: `useAssistente` (`visivel.ts`) diz quem vê a conversa, o convite ou nada. Painel lateral em `shell/Assistente.tsx`; no celular, `/salao/assistente`, pela linha em Mais, sem botão flutuante.

## Consultas aos dados da casa (F4-0374)
- **Consulta nova**: herde `ConsultaDaCasa` (`Api/ConsultaDaCasa.cs`) e registre em `AddConsultasDoAssistente`. Ela chama o mesmo caso de uso da rota equivalente, nunca SQL próprio, e declara `Rotas`: `ConsultasDoAssistenteTests` reprova se as permissões ou as áreas não forem as dessas rotas, ou se `Caminho` não for uma tela registrada. Permissão que só o serviço por trás da rota confere (ex.: `estoque:ver` em A pedir) vai em `Permissoes` e também em `PermissoesDoServico`.
- **Ordem no executor**: permissão, área ligada, assunto ligado. Só depois a consulta roda, com 15 s de prazo. O que a pessoa não pode ver nem é oferecido ao modelo.
- **O que nunca vai na resposta**: cliente, nome da comanda, observação de item, descrição de conta a receber, nome de funcionário e identificador interno. O teste confere o corpo que o provedor simulado recebeu.
- **Argumento** é só data ou opção fechada; campo a mais, tipo errado ou período acima de 366 dias é recusa. Valores saem já formatados em português, para o modelo não fazer conta. Listas param em 15 e dizem que há mais.
- **Assuntos** (`CategoriasDeDados`): vendas, cozinha, estoque, caixa, financeiro (com o resultado de eventos), cardapio (preço, custo e lucro). Cada um é uma configuração `assistente.dados-<id>` da organização, ligada por padrão. Quem muda precisa de `ia:configurar-dados` (só o dono), também por `/configuracoes/{chave}`: `SettingDefinition.Permissao` é exigida além da permissão geral.
- **Fora daqui**: "equipe" não é assunto ainda porque nenhuma consulta o usa; quem criar a primeira cria o assunto.
- **Lucro, pedidos e eventos** (F4-0379, `ConsultasDoAssistente.Gestao.cs`): `consultar_lucro_por_produto`, `consultar_a_pedir` e `consultar_resultado_de_eventos` montam a resposta a partir do DTO ou do caso de uso da tela, na mesma ordem. O resultado provisório diz "provisório" no próprio valor, além do `aviso`, porque o modelo pode repetir só o número. A comparação com os dias comuns e o quanto falta vender para empatar vêm do mesmo caso de uso da tela (F4-0364). Do evento vai o título, que é o que a pessoa pergunta; ficam fora a descrição, a atração, os nomes nos custos (quem recebeu), os títulos dos eventos na mesma hora e o evento pessoal inteiro. Ler o resultado de um evento encerrado o congela, como na tela.

## Limites e consumo (F4-0375, migração 1020)
- **Reserva**: `ConsumoDoAssistente` reserva o máximo de cada passo antes de chamar o provedor (`RegrasDoConsumo.MaximoDaEntrada` + `SaidaPorPasso`) e troca pelo gasto real depois. A trava por organização vem sempre antes de qualquer linha de conversa, senão há deadlock. Reserva com mais de 5 minutos é descartada.
- **Provedor**: mande `RegrasDoConsumo.SaidaPorPasso` como limite de saída, emita `ConsumoParcial` quando souber o uso e preencha `FimDoPasso.Consumo` (entrada com cache, saída com raciocínio). Sem consumo informado: falha sem texto custa zero e devolve a pergunta do dia; o resto é estimado pelo texto.
- **Dia e mês** são do fuso da organização, e a pergunta pertence ao dia em que foi feita. O limite do dia soma todas as unidades da pessoa.
- **Recusas**: 409 `limite-do-dia`, `teto-do-mes` ou `muitos-pedidos` (caberia sem as respostas em andamento). Teto no meio de uma pergunta com ferramentas: a troca termina `falhou` com `teto-do-mes`.
- **Avisos** `assistente.perto-do-teto` (80%) e `assistente.no-teto`, para quem tem `ia:ver-consumo`. "No teto" é quando o que sobra não paga nem a pergunta mais curta.
- **Permissões** `ia:configurar-limites` e `ia:ver-consumo`, só do dono nos perfis modelo. O total é da casa toda; as pessoas, só das unidades que quem olha pode ver.

## Ações com confirmação (F4-0376, migração 1030)
- **Ação nova**: herde `AcaoNaCasa` (`Api/AcoesDoAssistente.cs`) e registre em `AddAcoesDoAssistente`. `ProporAsync` só devolve um cartão ou o que falta perguntar; `ConfirmarAsync` chama o serviço da tela e só é alcançado por `POST /assistente/propostas/{id}/confirmar`. `ConsultasDoAssistenteTests` compara permissões e áreas com as `Rotas` declaradas.
- **Ensaio**: `PecasDaAcao.EnsaiarAsync` roda o serviço real e sempre desfaz tudo. Os valores do cartão saem daí, nunca de conta refeita no assistente nem do texto do modelo.
- **O id do cartão** é o id da comanda aberta ou da rodada lançada: confirmar de novo encontra feito. `DependeDe` liga o lançamento ao cartão de abertura da mesma conversa.
- **Na confirmação** tudo é decidido outra vez: permissão, área, `assistente.acoes`, assunto, sessão, prazo, versão da comanda e valores. Recusa `mudou` encerra o cartão; `sem-estoque`, `fora-do-horario`, `indisponivel` e `nao-permitida` o deixam aberto até vencer.
- **Tirar uma permissão** encerra a sessão da pessoa, e o cartão morre com ela.
- **Auditoria**: `IRequestContext.Assistida` põe `depois.assistente` (cartão, pedido, modelo) em todo registro que a ação gera; não há ação de auditoria própria para confirmar.
- **O modelo recebe** só produtos, preços, opções, mesas e números de comanda. Nome dado à comanda aparece no cartão da pessoa e nunca volta ao modelo.
- **`assistente.acoes`**: organização ou unidade, desligada por padrão, `ia:configurar-dados`. A tela muda a camada que está valendo; escolher por unidade pela primeira vez é pela rota `PUT /assistente/acoes`.
- **Desconto e cancelamento** (F4-0377, `Api/AcoesNaConta.cs`): herdam `AcaoNaConta`, que acha a comanda aberta e a linha dela (numerada na ordem do lançamento). `dar_desconto` declara só `comanda:ver`, como a rota; o limite é decidido no serviço, com os valores da comanda, no ensaio e de novo ao confirmar. O ensaio desfaz a reserva do limite do dia.
- **Recusa do motor dentro do ensaio**: o registro `acesso:negar` precisa de transação própria. Use a versão do serviço que lança a exceção (`GestaoDeDescontos.AplicarNaUnidadeAsync`) e registre depois: em `ProporAsync` ao pegar a exceção, na confirmação em `DepoisDaRecusaAsync`.
- **`LimiteDeDesconto`** só põe em palavras o limite de quem pede; quem decide é o motor. Quem não pode dar desconto nem recebe a ferramenta.
- **Motivo**: sem ele não há cartão, mas a recusa (limite, conta já paga) é dita antes de perguntar por ele.
- **Aviso da cozinha**: `PreparoDoItem` lê o `ResumoDaCozinha`; a etapa exata só para quem tem `cozinha:ver-fila`. Se o preparo começa depois do cartão, a recusa é `mudou`.
- **App**: `CartaoDaAcao.tsx` pede sempre direto ao servidor; sem conexão o botão espera, e nada vai para a fila.
