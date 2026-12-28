# Assistente de IA (módulo `Assistente`, S-12)

Aresta `Assistente -> Organizacao`. Decisões: ADR-043.

- **Chave da casa** (F4-0372, migração 0990): `ChaveDoAssistente` é o único caminho que lê ou grava `assistente_chaves`. Use `SituacaoDaChave.Efetiva` para saber com o que a unidade ativa trabalha; null é "sem IA aqui".
- **A chave aberta** só existe entre `ICofreDeChaves.Abrir` e o `IProvedorDeIa`. Nunca em DTO, exceção, log ou auditoria: use `Final`.
- **Rotas** (`Api/AssistenteEndpoints.cs`, `/assistente/...`): sessão, `ia:configurar-chave` e `DenyDuringImpersonation`. Recusa do provedor é 422 com `codigo`; a frase para a pessoa fica no front (`features/assistente/dados.ts`).
- **Provedor novo**: implemente `IProvedorDeIa` com endereço constante e `TransporteDosProvedores`, registre em `AddAssistente`, ponha onde criar a chave em `ONDE_CRIAR` (`JanelaDaChave.tsx`). Leia a documentação atual do provedor antes e anote a data na classe.
- **Mudou o que é enviado?** Mude `AvisoDeEnvio.Texto` e suba `Versao`: cada casa aceita de novo.
- **Área `assistente`** nasce desligada na Control Tower. No app, mostre algo dela só com `ligadaComCerteza("assistente")`, para não piscar enquanto a resposta não chega.
- **Testes**: `AssistenteEndpointsTests` troca o `HttpMessageHandler` por `ProvedorSimulado`; nenhum teste chama provedor real. Na suíte de isolamento não há `ASSISTENTE_MASTER_KEY`, então testar e salvar respondem 409.
- **Tela**: `/gestao/agenda/assistente`, aba de Configurações (`AbasDeConfiguracoes`), sem item próprio no menu; a busca acha por "Horário de funcionamento" e "Assistente".
