# F4-0329: Pedido pronto e item recusado avisam o garçom

**What to build:** Tipos `cozinha.pedido-pronto` (Aviso) e `cozinha.item-recusado` (Ação) no catálogo da central, só para o garçom responsável (`SomenteUsuario`, decisão 8). Pedido inteiro pronto avisa; Entregue resolve. Rota Recusar item com motivo (acabou, problema, outro) sob `cozinha:marcar-pronto`; com `cardapio:marcar-indisponivel` e motivo "acabou", marca o produto indisponível na unidade pelo contrato do Cardápio; cancelar o item resolve a Ação. Botão Recusar no quadro e no celular. Histórias 36 a 38, 41 a 44.

**Blocked by:** F4-0326

**Touches:** backend/src/Cozinha/**, backend/src/Notificacoes/Domain/** (tipos novos), backend/src/Cardapio/Application/** (contrato de indisponível, se faltar), backend/src/Api/**, frontend/app/src/features/cozinha/**, frontend/app/src/features/avisos/**, frontend/packages/api-client

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0760..0769

**Status:** done

- [x] Pronto do pedido gera um Aviso só ao garçom da comanda; outro garçom não recebe
- [x] Entregue faz o Aviso de pronto sumir (a central hoje só resolve Ações); item recusado não manda e-mail
- [x] Recusa gera Ação; cancelar o item resolve; "acabou" marca indisponível só com a permissão
- [x] Permitido, negado, outra organização; auditoria na mesma unidade de trabalho

## Fechamento

- O teste com a API real achou que `/sessao/permissoes` nunca devolvia `notificacao:*`: o sino ficava escondido para todos desde o F4-0305. Corrigido aqui, com teste.
- "Acabou" vale por unidade (`produtos_acabou_na_unidade`); `indisponivel` continua valendo para a organização.
- Desfazer a recusa não devolve o produto ao cardápio: alguém marca "Voltou".
- `cardapio:marcar-indisponivel` entrou nos modelos Garçom, Caixa, Gerente, Estoquista e Cozinha e bar. Perfis já criados nas organizações não mudam sozinhos.
- No celular, a tela cheia da comanda não tem sino; o garçom vê o aviso na lista de comandas.
