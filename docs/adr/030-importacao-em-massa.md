# 030. Importação em massa: modos, mapeamento salvo e execução em segundo plano

- Status: accepted
- Date: 2026-12-24

## Context
O motor neutro de importação (`Kernel/Importacao`, F4-0298) aplica uma planilha de uma vez (tudo ou nada, idempotente por id, desfazer) e roda dentro da requisição. F17 pede quatro entidades novas (fornecedores, mesas, métodos de pagamento personalizados, saldos iniciais de estoque), modos de importação, mapeamento livre de colunas lembrado por organização e importação grande sem prender a tela.

## Decision
Mesmo motor, sem segundo caminho de escrita. O modo (`criar`, `criar-e-atualizar`, `so-atualizar`) é um parâmetro do plano do importador (`PlanejarAsync(..., modo, ...)`, com implementação padrão para os importadores antigos). O mapeamento (coluna do arquivo para coluna do modelo) renomeia só o cabeçalho antes do plano e fica em `importacao_mapeamentos` (um registro por organização e tipo; a trilha guarda o histórico). Acima de 500 linhas de dados a rota só grava o arquivo em `importacao_execucoes` e responde 202; um serviço em segundo plano (`ExecutorDeImportacoes`, uma importação por vez) aplica com o mesmo motor, como a pessoa que pediu, apaga o arquivo ao terminar, grava estado, resumo e erros (relatório CSV sem o conteúdo das células) e avisa pela central. Como o apply é idempotente pelo id, reexecutar (reinício do servidor; quem consulta uma execução ainda pendente a recoloca na fila) escreve uma vez só. As rotas novas são por tipo (`/importacao/{tipo}/...`) e pedem `importacao:executar|ver-historico|desfazer|modelos-baixar`, só para o que não tem permissão própria; as cinco primeiras importações seguem nas rotas e permissões dos módulos.

## Consequences
Uma entidade nova é um `IImportadorDeCadastro` com `Colunas` e uma linha de registro. O progresso é 0 e 100 (a escrita é uma transação só); o custo é não mostrar porcentagem no meio. O arquivo fica no banco até a execução terminar. Desfazer é por id (o registro diz o tipo) e só recusa o que o importador sabe que mudou depois.

## Alternatives considered
Aplicar em lotes com progresso real: quebra o tudo ou nada e a idempotência por arquivo. Fila durável própria (tabela de jobs varrida por todas as organizações): exigiria leitura entre organizações; a retomada pela consulta e a idempotência bastam para o volume (até 2000 linhas).
