# Assistente de IA (módulo `Assistente`, S-12)

Aresta `Assistente -> Organizacao`. Decisões: ADR-043.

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
- **Consulta nova**: herde `ConsultaDaCasa` (`Api/ConsultaDaCasa.cs`) e registre em `AddConsultasDoAssistente`. Ela chama o mesmo caso de uso da rota equivalente, nunca SQL próprio, e declara `Rotas`: `ConsultasDoAssistenteTests` reprova se as permissões ou as áreas não forem as dessas rotas, ou se `Caminho` não for uma tela registrada.
- **Ordem no executor**: permissão, área ligada, assunto ligado. Só depois a consulta roda, com 15 s de prazo. O que a pessoa não pode ver nem é oferecido ao modelo.
- **O que nunca vai na resposta**: cliente, nome da comanda, observação de item, descrição de conta a receber, nome de funcionário e identificador interno. O teste confere o corpo que o provedor simulado recebeu.
- **Argumento** é só data ou opção fechada; campo a mais, tipo errado ou período acima de 366 dias é recusa. Valores saem já formatados em português, para o modelo não fazer conta. Listas param em 15 e dizem que há mais.
- **Assuntos** (`CategoriasDeDados`): vendas, cozinha, estoque, caixa, financeiro. Cada um é uma configuração `assistente.dados-<id>` da organização, ligada por padrão. Quem muda precisa de `ia:configurar-dados` (só o dono), também por `/configuracoes/{chave}`: `SettingDefinition.Permissao` é exigida além da permissão geral.
- **Fora daqui**: "cardápio e custos" e "equipe" não são assuntos ainda porque nenhuma consulta os usa; quem criar a primeira cria o assunto.
