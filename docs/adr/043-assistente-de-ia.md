# 043. Assistente de IA: a chave é da casa e nunca volta

- Status: accepted
- Date: 2026-12-28

## Context
A S-12 traz um assistente de IA pago pelo próprio cliente: a casa cria uma conta no provedor, cola a chave no sistema e escolhe o modelo (histórias 76 a 80, 97, 99 e 101). A chave gasta dinheiro de terceiro e os dados da casa saem para outra empresa. O F4-0372 liga a chave; a conversa e as ações vêm depois.

## Decision
- **Módulo `Assistente`**, que só conhece `Organizacao`. Cada provedor é um `IProvedorDeIa`; o resto do módulo não sabe qual é.
- **Uma linha por camada** (`assistente_chaves`, migração 0990, RLS): sem unidade vale para a organização; com unidade é a chave dela ou "sem IA" (linha sem chave). A unidade vence a organização (`RegrasDaChave.Efetiva`).
- **A chave é cifrada e só sai para o provedor.** AES-256-GCM, com a chave da organização derivada de `ASSISTENTE_MASTER_KEY` (HKDF) e a organização e a unidade autenticadas junto: linha copiada para outra casa não abre. Resposta, tela e auditoria têm só os quatro últimos caracteres. `SensitiveData` cobre os nomes dos campos e o formato das chaves.
- **Sem `ASSISTENTE_MASTER_KEY` o servidor sobe** e a tela diz que o recurso não está disponível. Valor malformado vale como ausente e deixa um erro no log, sem o valor.
- **O endereço do provedor é constante no código**, sem redirecionamento, com prazo de 20 s e resposta limitada. Do erro do provedor fica só o tipo, nunca o texto.
- **Salvar testa de verdade**: lista os modelos e faz um pedido mínimo ("Oi", 1 token), que é o único jeito de descobrir falta de crédito. O provedor é chamado fora da unidade de trabalho; o que foi lido antes é conferido de novo antes de gravar.
- **O aviso de envio é versionado no código** (`AvisoDeEnvio`). Trocar de provedor ou de versão do texto pede novo aceite, auditado com a versão.
- **`ia:configurar-chave`** é a permissão, sem limite por valor. Suporte impersonando não lê nem muda (`DenyDuringImpersonation`).
- **A área `assistente` nasce desligada** no catálogo da Control Tower (`LigadaPorPadrao = false`): a Flow4Tech a liga por organização, plano ou para todas.
- **Cliente HTTP próprio, sem SDK**: três chamadas simples, um transporte só para todos os provedores, trocado inteiro pelo provedor simulado nos testes. Nenhum teste chama provedor real.
- **Perguntas sobre os dados** (F4-0374): o modelo escolhe entre consultas prontas, cada uma sobre o caso de uso da rota que já mostra o mesmo, com as mesmas permissões e áreas. O modelo nunca escreve SQL nem informa organização, unidade ou pessoa. O dono desliga cada assunto para a casa inteira.
- **Ações com confirmação (F4-0376)**: a ferramenta de ação só deixa um cartão (`propostas_do_assistente`), escrito pelo servidor. Quem grava é o toque da pessoa, em uma rota que nenhuma ferramenta alcança, pelo mesmo serviço da tela. O cartão vale 5 minutos, para a mesma pessoa, sessão e unidade; se a comanda, a mesa ou um preço mudou, ele acaba. O id do cartão é a chave de idempotência. O cartão é calculado por um ensaio: a ação real roda e é desfeita, para não repetir regra de preço, promoção, estoque ou horário. As ações nascem desligadas (`assistente.acoes`).
- **Desconto e cancelamento (F4-0377)**: o assistente diz à pessoa o limite dela quando o desconto passa, embora a tela só diga que não pode; o limite é dela mesma e sai para o provedor de IA só nessa resposta. Cancelar vale para a linha inteira. Cortesia, brinde e cancelar a comanda inteira ficam na tela.
- **Limites de uso (F4-0375)**: perguntas por pessoa por dia (50) e teto do mês em tokens para a casa toda (sem teto até o dono escolher). Antes de cada chamada, o passo reserva o máximo que poderia gastar, com uma trava por organização; depois, o gasto informado pelo provedor entra no lugar. Assim perguntas simultâneas nunca passam do teto. O limite tem tabela própria, e não `ISettings`, porque quem o muda precisa de `ia:configurar-limites`, não de `organizacao:configurar`.

- **OpenAI e Google (F4-0378)**, com a documentação lida em 2026-12-28. OpenAI pela Responses API. Google pelo `generateContent`: o Google recomenda a Interactions API para projetos novos, mas mantém esta com suporte completo, e só para esta a lista de modelos diz quais respondem (`supportedGenerationMethods`). Nos dois vai `store: false`: nada da casa fica guardado lá por escolha nossa.
- **Modelos que não conversam em texto saem da lista pelo nome** (voz, imagem, vetores). A OpenAI não informa o que cada modelo faz; o que escapar é recusado ao salvar, porque a conferência leva uma ferramenta, como a conversa.

## Consequences
- Se o Google lançar modelos só na Interactions API, eles não aparecem na lista até o adaptador mudar.
- Perder ou trocar a `ASSISTENTE_MASTER_KEY` obriga cada casa a colar a chave de novo; nada mais se perde.
- Cada salvamento gasta alguns tokens da conta da casa.
- A versão da API do provedor (`anthropic-version`) é fixa no código; mudar exige ler a documentação e um deploy.
- Provedor novo (F4-0378) é uma classe com endereço constante, uma linha de registro e o texto de onde criar a chave na tela.
- Perto do teto, a reserva (maior que o gasto real) faz o assistente parar um pouco antes dos 100%.
- O sistema conta tokens, não reais: o preço é do provedor, muda por modelo e não está no código.

## Alternatives considered
- Chave da Flow4Tech para todos: a conta e o risco de uso seriam nossos, e o limite de gasto teria de ser nosso.
- Guardar a chave nas configurações em camadas (`ISettings`): elas têm histórico e voltam inteiras para a tela; segredo não pode ter nenhum dos dois.
- Endereço configurável por variável: permitiria mandar a chave para outro servidor por engano ou de propósito.
- `IHttpClientFactory`: registra os pedidos no log e, em Trace, os cabeçalhos.
