# F4-0347: A rotina de arquivamento não derruba o servidor quando o banco cai

**What to build:** `RodadaDeArquivamento` lista as organizações fora do `try` que protege cada uma. Se o banco estiver fora do ar nesse momento, a exceção sai do `ArquivamentoWorker` e o .NET encerra o host inteiro (`BackgroundServiceExceptionBehavior.StopHost`, o padrão). A falha ao listar passa a ir para o log técnico (`arquivamento.rodada-falhou`) e a próxima volta tenta de novo, como o F4-0319 já faz na restauração. Pedido do dono em 2026-12-26.

**Blocked by:** F4-0319 (mesma pasta de código; esta branch parte da dele)

**Touches:** backend/src/Infrastructure/Archive/ArquivamentoServices.cs, backend/tests/Flow4Tech.Tests/ArquivamentoWorkerTests.cs, docs/agents/dados-e-tenant.md

**Nature:** objective

**tdd-scope:** o worker real num host, com o banco inacessível

**Status:** done

- [x] Com o banco fora do ar, o host continua no ar, a falha vai para o log e a volta seguinte roda
- [x] Parar o host continua encerrando a rotina
- [x] A rotina continua desligada por padrão (sem mudança em `Program.cs`)
