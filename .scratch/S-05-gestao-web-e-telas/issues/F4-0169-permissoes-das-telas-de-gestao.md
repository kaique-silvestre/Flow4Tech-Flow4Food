# F4-0169: session permissions include the management screens

**What to build:** `GET /sessao/permissoes` não devolvia `cliente:`, `reserva:`, `promocao:` nem `organizacao:configurar`: na API real as telas de clientes, reservas, promoções e agenda diziam "sem permissão" a todos (a API simulada dos testes de navegador escondia isso).
**Blocked by:** nenhum
**Touches:** backend/src/Api/PermissoesDoUsuarioEndpoints.cs, backend/tests/Flow4Tech.Tests/PagamentosEndpointsTests.cs
**Nature:** objective
**tdd-scope:** required
**Status:** done

- [x] O teste da rota falha antes e passa depois: o dono recebe as permissões das telas de gestão; o garçom não recebe `organizacao:configurar`.
