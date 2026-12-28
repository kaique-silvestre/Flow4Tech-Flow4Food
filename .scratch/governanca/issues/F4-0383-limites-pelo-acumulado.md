# F4-0383: Limites de desconto, estorno e sangria medidos pelo acumulado

**What to build:** os limites por operação (`maxPercentual`, `maxValorCentavos`) de `comanda:desconto`, `pagamento:estornar` e `caixa:sangria` são medidos só sobre a operação pedida, então repetir a operação contorna o limite (gerente com 20% chega a cerca de 89% em dez descontos). Passam a ser medidos pelo acumulado do objeto: o desconto, por tudo que já foi dado à mão na comanda (e no item) mais o pedido, sobre o consumo original; o estorno, por tudo que já foi devolvido de cada pagamento mais o pedido; a sangria, por tudo que já saiu da gaveta no turno mais o pedido. Desconto de promoção, cortesia e brinde não entram na conta do desconto. O suprimento continua por operação. Os valores dos perfis de fábrica não mudam.

**Blocked by:** F4-0382 (a medida depende de a leitura valer depois da trava)

**Touches:** backend/src/Comandas/Domain/Desconto.cs, backend/src/Comandas/Application/GestaoDeDescontos.cs, backend/src/Pagamentos/Application/GestaoDePagamentos.cs, backend/src/Caixa/Application/GestaoDeMovimentosDoCaixa.cs, testes dessas áreas, docs/agents/salao.md, docs/agents/autorizacao.md

**Nature:** objective

**tdd-scope:** as regras puras de medida do desconto, e as rotas reais de desconto, estorno e sangria com o perfil gerente de fábrica

**Status:** done

- [x] Segundo desconto que leva o acumulado da comanda acima do percentual ou do valor do limite é recusado (403) e nada é gravado; dentro do limite, passa
- [x] Desconto por item conta também para o acumulado da comanda, e desconto de promoção, cortesia e brinde não contam
- [x] Um desconto percentual sozinho, no limite exato, continua aceito mesmo quando o arredondamento ao centavo passa da fração
- [x] Estornos parciais do mesmo pagamento somam para o limite
- [x] Sangrias do mesmo turno somam para o limite; suprimento não soma
