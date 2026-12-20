# Migração do sistema antigo: extração e conferência (F4-0255)

Para quem roda a virada do piloto. A ferramenta `backend/tools/Legado` lê uma **cópia restaurada** do banco do sistema antigo, só leitura, e gera as planilhas que as telas de importação do sistema novo aceitam, mais listas para digitar à mão. Depois da carga, o comando `conferir` compara antigo e novo. A ferramenta nunca grava em nenhum dos dois bancos e não pertence ao produto: é descartável.

## Regras que não mudam
- **`--copia-restaurada` é uma confirmação digitada, não uma prova**: a ferramenta só confere que o nome digitado é o do banco da conexão. Ela **não detecta** um túnel (SSH, proxy) para o banco de produção que tenha o mesmo nome. Antes de rodar, confira você mesmo: o host e a porta da `LEGADO_DATABASE_URL` são os da máquina onde você restaurou o dump (`SELECT inet_server_addr(), inet_server_port(), pg_postmaster_start_time()` na própria conexão), nenhum túnel ou `port-forward` está aberto, e a hora de início do servidor é posterior ao restore.
- Nunca aponte para o banco de produção do antigo. Restaure um dump em um PostgreSQL local (ou de ensaio) e use essa cópia. A ferramenta recusa host que não seja `localhost`/`127.0.0.1`/`::1`/socket (saída 2); só `LEGADO_PERMITIR_BANCO_REMOTO=sim` libera, e só para uma cópia que você mesmo restaurou.
- Segredos só por variável de ambiente, nunca na linha de comando e nunca em arquivo: `LEGADO_DATABASE_URL` (cópia do antigo) e `NOVO_DATABASE_URL` (só para `conferir`; use a credencial da aplicação, a ferramenta lê com a organização informada). Nada disso é impresso.
- Só um cliente sai do banco: o `--tenant` (piloto = 4). Os demais são filtrados na própria consulta.
- Senhas do antigo (hash) nunca são lidas nem migradas. Cada pessoa cria a senha no sistema novo (convite).
- Valores em centavos. Preços, contas, comissões e histórico **nunca** são arredondados nem corrigidos: o que não cabe vai para `pendencias.csv` com o motivo. A única exceção são os **saldos iniciais de estoque**: quantidade x custo médio (4 casas no antigo) é arredondada para o centavo mais próximo, metade para longe do zero (a regra do produto), e **cada caso é declarado** em `arredondamentos.csv` (entidade, id do antigo, item, valor exato, valor enviado, diferença) e somado na saída do comando. Quantidades nunca são arredondadas: as que não cabem em 3 casas na unidade base vão para as pendências.
- O antigo não tem tabela de clientes: não existe planilha de clientes nesta migração.
- Código dos produtos: o antigo não tem código; a ferramenta gera `L<id do antigo>` (padrão aceito pelo dono).

## Passo a passo
0. **Organização de destino limpa**: antes da **primeira** carga, a organização no novo não pode ter nenhum destes cadastros (cardápio, insumos, fornecedores, saldos, receitas, comissões, contas, histórico). O que já existir e não vier da extração aparece na conferência como `a-mais-no-novo`.
1. **Restaurar a cópia** do antigo em um banco local de ensaio. Anote a data/hora do dump.
2. **Ensaio anonimizado** (pode ser compartilhado): `LEGADO_DATABASE_URL=... dotnet run --project backend/tools/Legado -- extrair --saida ./extracao-ensaio --tenant 4 --copia-restaurada <nome do banco restaurado> --anonimizar`. Nomes, telefones, e-mails, documentos e observações livres não saem; números e relações ficam. A mesma pessoa tem o mesmo pseudônimo em todos os arquivos.
3. **Extração real** (contém dados pessoais; guarde só na máquina de quem opera): o mesmo comando sem `--anonimizar`, com a pasta de saída `./extracao`. `--copia-restaurada <nome do banco>` é obrigatório e tem de ser igual ao banco da conexão: um túnel para a produção em `localhost` é recusado por isso. A ferramenta também recusa quando o antigo e o novo apontam para o mesmo banco, e abre o antigo em transação somente leitura (o banco recusa qualquer escrita). Opções que importam:
   - `--fuso` e `--virada`: fuso e hora da virada do dia **da unidade no novo sistema** (padrão `America/Sao_Paulo`, `05:00`). O histórico é agrupado pelo dia operacional. **Confirme a hora da virada na configuração da unidade do piloto**; o comando imprime o fuso e a hora que usou: confira.
   - `--fuso-do-banco`: fuso em que o antigo gravou as datas. Padrão `UTC` (o antigo grava com `datetime.utcnow()` e `now()` do servidor; os relatórios dele usam America/Sao_Paulo). **Quando chegar o export real, confira o fuso com algumas comandas conhecidas** (hora do fechamento no antigo contra o que o dono lembra).
   - `--hoje aaaa-mm-dd`: só para ensaio; o histórico aceita só dias já encerrados.
   - `--max-linhas` / `--max-bytes`: limites das planilhas (padrão 2000 linhas e 1 MB, os do importador). Um dia nunca é cortado ao meio.
   - A pasta de saída tem de estar vazia ou ser de uma extração anterior (tem `resumo.json`); a ferramenta recusa qualquer outra pasta e só apaga o que ela mesma criou. Rodar de novo gera arquivos idênticos.
4. **Ler a lista de pendências** (`pendencias.csv`, abaixo) e resolver o que for possível **no antigo** (ou decidir digitar à mão no novo). Se corrigir algo no antigo, restaure a cópia de novo e refaça a extração: a conferência exige que o antigo seja o da extração.
5. **Carregar as planilhas, nesta ordem**, pelas telas de importação (ou pelas rotas; cada uma mostra a prévia antes de gravar). A ordem também está em `resumo.json` (`ordemDeCarga`):
   1. `01-cardapio-NNN.csv` (cardápio: categorias e produtos)
   2. `02-estoque-NNN.csv` (insumos, fornecedores e saldos iniciais)
   3. `03-fichas-NNN.csv` (receitas)
   4. **Passo manual da equipe**: cadastre na tela de Equipe cada garçom com conta vinculada, com o **mesmo nome** que está em `lista-equipe.csv`/`04-comissoes`. Sem isso a importação de comissões recusa.
   5. `04-comissoes-NNN.csv` (comissões em aberto)
   6. `05-contas-a-pagar-NNN.csv` (contas em aberto)
   7. `06-historico-NNN.csv` (histórico resumido por dia; um arquivo por vez, em ordem)
   Se uma planilha tiver vários arquivos (`-001`, `-002`), carregue todos. Uma planilha com erro é recusada inteira: corrija a causa e carregue de novo; repetir a carga não duplica nada.
6. **Digitar as listas** (não há planilha de importação para elas): `lista-equipe.csv` (pessoas, função e se eram donos), `lista-metodos-de-pagamento.csv`, `lista-compras-em-aberto.csv`. Hash de senha não vem em nenhuma.
7. **Conferir**: `LEGADO_DATABASE_URL=... NOVO_DATABASE_URL=... dotnet run --project backend/tools/Legado -- conferir --extracao ./extracao --saida ./conferencia --organizacao <guid> --unidade <guid> --copia-restaurada <nome do banco>`. Passe os mesmos `--fuso`, `--virada` e `--fuso-do-banco` da extração (a conferência recusa valores diferentes dos de `resumo.json`). Saída 0 = fechou com diferença zero; 1 = há divergência; 3 = sem divergência, mas há item digitado à mão que o operador ainda não confirmou (ver abaixo); 2 = erro de uso ou de conexão. Erros do banco aparecem só como `SQLSTATE` e etapa, nunca com o texto do banco (pode conter dados).
8. **Repetir** os passos 5 a 7 quantas vezes precisar: a carga é idempotente.

## Como ler `pendencias.csv`
Colunas: `entidade;legado_id;item;motivo;situacao;valor_centavos`.
- `situacao = nao-enviado`: o registro **não está em nenhuma planilha**. Alguém decide: corrigir no antigo e extrair de novo, digitar à mão no novo, ou abrir mão.
- `situacao = enviado-com-aviso`: foi enviado, mas algo ficou de fora (por exemplo, a visão do dia por produto não fecha com o total do dia, ou um telefone grande demais foi descartado). Nada foi ajustado.
Motivos mais comuns: produto sem preço ou sem categoria; categoria duplicada ou com mais de dois níveis; insumo com unidade que o novo não tem (caixa, vazia); nome repetido; saldo com quantidade acima de 1.000.000 ou com mais de 3 casas na unidade base; estoque negativo ou sem custo médio; receita com insumo que não foi enviado; garçom com nome repetido; conta sem fornecedor, com valor zero ou vencimento fora da janela; comanda ou caixa **abertos** no antigo (feche ou cancele antes da virada).
Conversões feitas sem perda estão em `resumo.json` (`conversoes`): kg vira g e litro vira ml (x1000, exato; as bases do novo são só un, g e ml). Categorias com o mesmo nome (mesma grafia após normalizar) são recusadas as duas, com o motivo: **passo manual**: escolha qual vale, renomeie ou una no antigo e extraia de novo (não há opção para escolher sozinha). O código dos produtos é gerado como `L<id do antigo>`, porque o antigo não tem código.

## DECISÃO PENDENTE DO DONO: taxa de serviço de 10%
**Ainda não foi decidida.** No antigo o total da comanda é antes da taxa e os pagamentos incluem a taxa. O dono precisa escolher entre (a) o total do dia como está hoje, **sem** a taxa, e (b) o total igual ao que foi recebido, **com** a taxa (é assim que o novo sistema conta vendas). Enquanto não escolher, a visão por método de pagamento cai nos dias com taxa. **A carga com dados reais espera essa escolha**; o ensaio com dados sintéticos ou anonimizados pode seguir.

## Antes de virar: o antigo precisa estar quieto
Todas as comandas fechadas ou canceladas, caixa fechado e `estoque_reservado` zerado. A ferramenta avisa (pendência) por comanda aberta, por caixa aberto e por insumo com estoque reservado. Comandas canceladas não migram, mas são declaradas por contagem e soma; um status desconhecido vai para as pendências, um a um.

## Outros arquivos
- `nao-migrado.csv`: **toda linha do cliente termina em algum lugar**: por tabela do antigo, o destino (`migrado`, `lista`, `nao-migrado`, `pendencia`, `global`, `nao-lido` para linha que aponta para registro de outro cliente: só contada, sem ids; a soma das linhas de cada tabela é igual à contagem bruta do cliente) e o número de linhas, lido no mesmo instante dos dados. Uma tabela que a ferramenta não conhece aparece como `nao-classificada` e é avisada no console: decida se migra.
- `historico-pagamentos-por-dia.csv`: por dia, soma dos totais, soma dos pagamentos e a diferença. No antigo o `total` da comanda é depois do desconto e **antes** da taxa de serviço de 10%, e `pagamentos.valor` inclui a taxa, então nos dias com taxa a visão por método de pagamento não fecha com o total e fica de fora (com a causa e as comandas em `pendencias.csv`). Nada é ajustado para caber. A conferência imprime a mesma informação.
- Os totais por dia do novo não batem com o relatório impresso do antigo quando a virada não é meia-noite: o antigo usa o dia do calendário, o novo o dia operacional.
- Os pseudônimos do modo anonimizado (`Produto 7`, `Pessoa G3`) podem ser ligados de volta a pessoas por quem tem a cópia do antigo (o id é o do antigo): trate os arquivos anonimizados como confidenciais para quem tem a cópia.
- `arredondamentos.csv`: cada saldo inicial enviado com valor arredondado (a conferência espera exatamente o valor declarado; um centavo diferente continua sendo divergência). Também no modo anonimizado (com os rótulos anônimos).
- `mapeamento.csv`: antigo para novo (entidade, id do antigo, chave, enviado, valor, quantidade). Com `--anonimizar` não desfaz o anonimato. Na conferência sai também `mapeamento-conferido.csv`, com o id novo.
- `resumo.json`: tenant, regras usadas, ordem de carga, contagens e SHA-256 de cada arquivo.

## Ler a conferência
Linhas `antigo - pendências = esperado` contra o `novo` (contagens e somas de cadastros e saldos; totais de relatório são do F4-0238). Em `divergencias.csv`:
- `falta-no-novo`: enviado em planilha e ausente no novo (planilha não carregada, desfeita ou apagada). Carregue de novo.
- `valor-diferente` / `quantidade-diferente`: o novo foi alterado depois da carga, ou a planilha carregada não é a desta extração. Descubra quem mexeu antes de recarregar.
- `a-mais-no-novo`: existe no novo e não veio da extração nem era pendência (carga duplicada de outra origem, ou criado à mão sem constar). Confira.
- `cobertura`: o antigo mudou depois da extração (a cópia não é a mesma). Refaça a extração.
- `contagem`: o mapeamento não bate com antigo menos pendências.
`resolvidas-a-mao.csv` lista o que era pendência e já existe no novo (digitado). A conferência compara o valor digitado com o do antigo quando o antigo tem valor (igual = resolvida; diferente = divergência `digitada-diferente`). A quantidade também é comparada (valor certo com quantidade errada é divergência). Receita digitada à mão não tem valor no antigo: só uma pessoa pode confirmá-la (o console avisa). Quando o antigo não tem valor para comparar, o item entra em `a-confirmar.csv` e **a conferência não fecha (saída 3)** até o operador confirmá-lo: crie um arquivo CSV `entidade;item` (uma linha por item, como impresso no console, ex.: `produto;Suco`) e passe `--confirmadas <arquivo>`. Em modo anonimizado a conferência não escreve nomes reais do novo (usa `novo <id>`).
Divergência não se "ajusta": corrija a causa (carga, antigo ou digitação) e rode `conferir` outra vez.

## Descarte
Ao fechar a virada: apague a cópia restaurada do antigo (banco e dump), a pasta `extracao` e a de `conferencia` (têm dados pessoais; só a anonimizada pode ficar), e o histórico do shell que tenha as URLs. A ferramenta e este roteiro não precisam ser mantidos no produto.

## Testes
`dotnet test backend/tools/Legado.Tests` (precisa de Docker: PostgreSQL real). Cobrem o ciclo completo contra um antigo sintético difícil (nulos, nomes duplicados, inativos, unidades inexistentes, receitas com insumo faltando, dia que não fecha, acentos, 3 casas), duas voltas sem duplicar, divergência plantada, ausência de escrita no antigo, isolamento entre clientes e anonimização.
