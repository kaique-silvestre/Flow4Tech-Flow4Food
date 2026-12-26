# F4-0329: Pedido pronto e item recusado avisam o garçom

**What to build:** Tipos `cozinha.pedido-pronto` (Aviso) e `cozinha.item-recusado` (Ação) no catálogo da central, só para o garçom responsável (`SomenteUsuario`, decisão 8). Pedido inteiro pronto avisa; Entregue resolve. Rota Recusar item com motivo (acabou, problema, outro) sob `cozinha:marcar-pronto`; com `cardapio:marcar-indisponivel` e motivo "acabou", marca o produto indisponível na unidade pelo contrato do Cardápio; cancelar o item resolve a Ação. Botão Recusar no quadro e no celular. Histórias 36 a 38, 41 a 44.

**Blocked by:** F4-0326

**Touches:** backend/src/Cozinha/**, backend/src/Notificacoes/Domain/** (tipos novos), backend/src/Cardapio/Application/** (contrato de indisponível, se faltar), backend/src/Api/**, frontend/app/src/features/cozinha/**, frontend/app/src/features/avisos/**, frontend/packages/api-client

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0760..0769

**Status:** ready-for-agent

- [ ] Pronto do pedido gera um Aviso só ao garçom da comanda; outro garçom não recebe
- [ ] Entregue faz o Aviso de pronto sumir (a central hoje só resolve Ações); item recusado não manda e-mail
- [ ] Recusa gera Ação; cancelar o item resolve; "acabou" marca indisponível só com a permissão
- [ ] Permitido, negado, outra organização; auditoria na mesma unidade de trabalho
