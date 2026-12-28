# F4-0367: A pedir: o que está faltando, por fornecedor

**What to build:** Aba "A pedir" em Compras: insumos abaixo do mínimo agrupados por fornecedor, com quanto ainda dura, a quantidade sugerida já na embalagem e o prazo para pedir. O que já está numa compra aberta aparece como "Já pedido". Histórias 46 a 51.

**Blocked by:** F4-0366

**Touches:** backend/src/Compras/**, backend/src/Estoque/** (contrato de consumo), backend/src/Api/**, frontend/packages/api-client, frontend/app/src/features/compras/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0940..0949

**Status:** done

- [x] FsCheck: a sugestão nunca fica abaixo do necessário e é múltipla da embalagem
- [x] Desconta o que ainda falta chegar, também em compra recebida em parte
- [x] Insumo sem consumo recente não divide por zero nem diz quanto dura
- [x] Sem fornecedor preferido fica à parte, com atalho para o cadastro; axe limpo
