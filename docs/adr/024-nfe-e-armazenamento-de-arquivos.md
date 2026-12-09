# 024. NF-e e armazenamento de arquivos

- Status: proposed
- Date: 2026-12-09

## Context
A compra pode chegar como XML de NF-e enviado pelo usuário. O arquivo é entrada não confiável, a mesma nota não pode entrar duas vezes, o original precisa ser guardado e não existe armazenamento de objetos na hospedagem atual (ADR-009).

## Decision
- **Leitura** (`LeitorDeNfe`, domínio de Compras): DTD proibido, sem resolvedor (nada é buscado), até 512 KiB, 32 níveis, 10.000 elementos e 100 itens; o tipo é conferido pelo conteúdo (namespace da NF-e, modelo 55, chave de acesso com dígito verificador, CNPJ do emitente igual ao da chave) e a nota precisa do protocolo de autorização (`cStat` 100 ou 150). A assinatura digital não é verificada e a SEFAZ não é consultada.
- **Envio**: base64 em JSON, para manter o contrato OpenAPI. Dois passos sem rascunho no servidor: a leitura não grava; a confirmação recebe o arquivo de novo e os valores sempre vêm dele, nunca do cliente.
- **Compra**: sempre por `GestaoDeCompras` (`RegistrarAsync` ou `ReceberAsync`), na mesma unidade de trabalho da nota, do arquivo, do casamento lembrado e da auditoria.
- **Custo da linha**: produto menos desconto, mais frete, seguro, outras despesas, IPI, ICMS-ST e FCP-ST.
- **Chave de acesso**: tabela própria (`compra_notas`) com índice único por organização apenas entre notas ativas. Estornar ou cancelar a compra desativa a nota, que então pode ser importada de novo.
- **Arquivo original**: porta `IArquivosDeNota`; a implementação atual grava `bytea` no PostgreSQL, sob RLS, sem UPDATE nem DELETE para a aplicação.

## Consequences
- O arquivo entra na mesma transação e no mesmo isolamento dos dados, sem serviço novo. O banco cresce até 512 KiB por nota e produção não tem backup (ver `docs/agents/project.md`).
- Trocar por armazenamento de objetos é uma nova implementação da porta e uma carga dos arquivos existentes.
- Um XML sem protocolo (a `NFe` solta) é recusado.
- Ainda não há rota para baixar o original.

## Alternatives considered
- Armazenamento de objetos agora: mais um serviço, credencial e custo para poucos arquivos pequenos.
- Rascunho da nota no servidor entre os dois passos: estado a expirar sem ganho, porque o arquivo é pequeno.
- Chave única para sempre: um casamento errado, estornado, impediria corrigir pela própria nota.
- `multipart/form-data`: exigiria proteção de antiforgery e saída do cliente gerado.
