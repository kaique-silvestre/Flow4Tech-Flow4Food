# F4-0262: Lacunas do app achadas ao escrever os guias

**What to build:** Corrigir, antes do piloto, os pontos em que o app não deixa a pessoa fazer o que o perfil dela permite, ou oferece o que o servidor recusa. Achados do F4-0257.

**Blocked by:** None (dono, 2026-12-22: todas as lacunas entram antes do piloto)

**Nature:** mixed

**Status:** done ("Por assento" escondido até o lançamento marcar o assento; perfis de fábrica sem mudança, decisão do dono)

- [x] Comissões: o menu exige `equipe:ver`, então Financeiro (paga) e Garçom (vê as próprias) não chegam à tela (confirmado no código)
- [x] Caixa vê "Estornar pagamento", mas o perfil não tem a permissão e o servidor recusa
- [x] Celular: "Mais" não leva a Relatórios, Resumo do dia, Dashboard, Clientes, Promoções, Equipe nem Calendário
- [x] Abrir comanda sem internet não entra na fila, ao contrário do ADR-015
- [x] Recarregar sem internet leva à tela de entrada, sem como entrar
- [x] Caixa pode vender fiado, mas "Fechar conta" não deixa escolher o cliente
- [x] "Por assento" aparece na divisão, mas o lançamento não marca assento
- [x] Gerente não altera o preço de um produto existente
- [x] Estoquista e Financeiro entram em Comandas e recebem aviso de falta de permissão

Só o primeiro item foi reconferido no código pelo orquestrador; os demais vêm do relatório do F4-0257 e devem ser reproduzidos antes de corrigir.

## Perfis de fábrica: decisões do dono (achadas no F4-0249)
Dono, 2026-12-22: os perfis ficam como estão por enquanto; a lista abaixo é só registro, fora deste ticket.
Nenhum perfil foi mudado. Diferenças contra `02d`, conferidas em `ModelosDePerfil`:
- [ ] Caixa: não estorna, não dá desconto e não abre comanda nem lança item
- [ ] Gerente: não altera preço (`cardapio:preco-alterar`)
- [ ] Garçom: cancela item sem limite (`02d` restringe) e não reimprime
- [ ] Estoquista: não ajusta estoque e não vê o calendário
- [ ] Financeiro: não vê DRE, custos, equipe nem clientes
Lista completa em `packets/F4-0249.md`.
