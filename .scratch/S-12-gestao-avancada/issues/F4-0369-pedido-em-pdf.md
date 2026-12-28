# F4-0369: Pedido em PDF para baixar ou compartilhar

**What to build:** O pedido vira um PDF com casa, fornecedor, número, data prevista, itens e observação. No computador, baixa. No celular, abre o compartilhar do aparelho, com o WhatsApp entre as opções. Preço só sai se o cadastro do fornecedor permitir. Histórias 53, 54, 56.

**Blocked by:** F4-0368

**Touches:** backend/src/Compras/**, backend/src/Infrastructure/** (escritor de PDF), backend/src/Api/**, frontend/packages/api-client, frontend/app/src/features/compras/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0960..0969

**Status:** ready-for-agent

- [ ] Abre em leitor comum, com acentos e mais de uma página; texto conferido no teste
- [ ] Sem preço quando o fornecedor não permite, e nunca para quem não tem `compra:ver-precos`
- [ ] Aparelho sem compartilhamento cai no download
- [ ] Compartilhar não marca como enviado sozinho: a tela pergunta
