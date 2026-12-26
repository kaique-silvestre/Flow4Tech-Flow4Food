# 036. Ciclo de vida dos dados: arquivamento mensal na camada fria, sem particionar

- Status: accepted
- Date: 2026-12-24

## Context
Produção não tem backup de banco e o banco cresce sem fim com comandas, pagamentos e eventos entregues. A camada fria (F4-0315, `IArmazenamentoFrio`/`CamadaFria`) guarda arquivos compactados e criptografados; os agregados mensais (F4-0307) respondem relatórios longos sem ler linha a linha; os prazos de retenção vêm da plataforma (F4-0317).

## Decision
- **Rotina por organização e mês** (`ArquivamentoMensal`, `src/Infrastructure/Archive`): (1) garante os agregados mensais; (2) exporta cada tabela do mês em JSON Lines (`to_jsonb` da linha) para a camada fria; (3) **lê de volta** e confere contagem e SHA-256; (4) grava `arquivamentos` (estado `exportado`, manifesto por tabela); (5) congela `relatorio_mes` e apaga em lotes de 500, filhos antes dos pais, sob a RLS da organização; (6) audita. Falha em qualquer passo para antes do seguinte; a rodada seguinte retoma dos arquivos já registrados (relidos e conferidos de novo contra o registro antes de apagar).
- **Só apaga o que está no arquivo verificado.** `arquivamento_apagar` (SECURITY DEFINER, mesma organização da sessão, RLS forçada) apaga a linha se a chave bate E o JSON atual é igual a uma linha lida do arquivo. Venda nova ou linha alterada depois da exportação não casa e fica; contagem diferente desfaz o lote.
- **Escopo da v1** (`vendas`): comandas fechadas ou canceladas do mês e filhos (rodadas, itens, opções, consumos, pagamentos, estornos, descontos, divisões e partes), `outbox_eventos` já entregues, `avisos` lidos ou resolvidos, lembretes entregues. Ficam no banco: comanda aberta, comanda ligada a fiado, voucher, reserva ou junção, saldos, cadastros, contas, agregados. **Movimentos de estoque não entram** (a conferência soma × saldo e as chaves de compras dependem deles; fica para um ticket próprio).
- **Reconstrução** dos relatórios (ADR-025) só vale para meses quentes: com algum mês congelado ela é recusada inteira (409 `mes-arquivado`), porque reexecutaria eventos que já saíram.
- **Desligada por padrão.** O worker só existe com `COLD_STORAGE_MASTER_KEY`, só roda com `Flow4Tech:Arquivamento:Ligado=true`, só apaga com `Flow4Tech:Arquivamento:Apagar=true` e S3 configurado (disco é dev), dentro da janela UTC configurada, uma organização por vez. Sem provedor: exporta e confere, sem apagar. O primeiro arquivamento real exige `pg_dump` manual e OK do dono.
- **Não particionar agora.** RLS por linha, apagamento por organização e mês em lotes por índice e a camada fria bastam na escala atual; particionar por mês exige recriar as tabelas grandes (migração pesada, sem backup). **Gatilho para reavaliar:** a maior tabela operacional passar de ~50 GB ou o apagamento de um mês de uma organização passar de 30 min na carga de 12 meses (ferramenta `backend/tools/Carga`).

## Consequences
O banco para de crescer sem fim sem arriscar dado: o arquivo é provado antes de qualquer `DELETE`. Relatórios antigos respondem pelos agregados; detalhe antigo e restauração (F4-0319) vêm do arquivo. A reconstrução total dos relatórios deixa de existir depois do primeiro mês arquivado. Um mês com linha tardia (por exemplo um estorno) que referencia um pagamento ou comanda arquivada para na FK: a rodada falha sem perda (o registro fica `exportado`, o arquivo tem tudo o que saiu). **Destrave:** o suporte copia a linha tardia para fora (`pg_dump` da linha), remove-a como owner e a rodada seguinte retoma dos mesmos arquivos; nunca se re-exporta um mês parcialmente apagado (sobrescreveria o arquivo com menos linhas). Uma retomada após queda no meio do apagamento é sucesso: lotes cujas linhas já não existem contam como feitos, e `arquivamento_apagar` só roda com o registro `exportado` do mês.

## Alternatives considered
Particionamento por mês (migração pesada, sem backup). `DELETE` por intervalo de datas (apagaria venda concorrente). Grant de `DELETE` nas tabelas append-only (quebra a garantia de somente-inserção em todo o sistema).
