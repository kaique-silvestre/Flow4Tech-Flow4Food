# F4-0382: A escrita na comanda só vale sobre a versão que ela mesma leu

**What to build:** toda escrita versionada da comanda lê comanda, itens e pagamentos ANTES de travar a linha (`AvancarVersaoAsync`) e não relê depois. Como a trava compara a versão do banco só com a versão enviada pelo cliente, uma chamada enviada com a versão seguinte, que chega à trava logo depois de uma escrita concorrente gravar, passa na comparação e segue com os dados lidos antes. Efeito provado na varredura de 2026-12-28: `POST /comandas/{id}/fechar` com versão+1 junto de um lançamento fecha a comanda com item lançado e sem pagamento (14 de 120 tentativas). A correção: a trava só é pedida quando a versão enviada é a versão LIDA por esta unidade de trabalho (`VersaoDaComanda.AvancarAsync`); se não for, a resposta é a mesma falha de versão de hoje. Vale para fechar, receber, remover taxa, cancelar item, lançar rodada, desconto, cortesia e brinde, editar e cancelar a comanda, dividir a conta e trocar de mesa. A transferência de itens já relia itens e pagamentos depois da trava; passa pela mesma porta por causa dos dados da própria comanda.

**Blocked by:** nada

**Touches:** backend/src/Comandas/Application (VersaoDaComanda.cs e os serviços `Gestao*`), backend/tests/Flow4Tech.Tests/VersaoLidaEndpointsTests.cs, backend/tests/Architecture, docs/agents/salao.md

**Nature:** objective

**tdd-scope:** a rota real, com outra escrita da mesma comanda gravada entre a leitura da chamada e a trava dela (`ComandasComEscritaAntesDaTrava`)

**Status:** done

- [x] Fechar, receber, cancelar item, lançar, dar desconto e cancelar a comanda com versão+1, depois de outra escrita gravar entre a leitura e a trava, respondem 409 `versao` e não gravam nada
- [x] Nenhum serviço de Application chama `AvancarVersaoAsync` direto, só pelo `VersaoDaComanda.AvancarAsync` (teste de arquitetura)
- [x] As corridas com a mesma versão continuam com um vencedor só
