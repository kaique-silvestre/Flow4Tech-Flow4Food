# F4-0287: Cobrança

**What to build:** Registrar pagamento (valor, data, referência) que renova o período pago e tira do atraso, ajuste de cobrança até o limite, tela Cobrança com MRR, atrasos (tolerância restante) e vencimentos, receita no cockpit; atrás de uma porta de cobrança. **Decisão 4 da spec aprovada em 2026-12-20** (adotada a recomendação: manual agora, provedor depois). Histórias 43 a 45.

**Blocked by:** F4-0286; decisão (aprovada: recomendação, 2026-12-20) 4 do dono

**Touches:** backend/src/Plataforma/**, backend/migrations/0410_*, backend/src/Api/**, frontend/control/src/features/cobranca/**

**Nature:** mixed

**Status:** done

- [ ] Pagamento registrado tira a organização do atraso e da suspensão por inadimplência
- [ ] Ajuste acima do limite do perfil é recusado
- [ ] MRR e atrasos batem com o semeado
- [ ] Valores em centavos (`Money`)

Decisão do dono (2026-12-21): pagamento soma 30 dias a partir do maior entre vencimento e hoje e reativa a suspensa; ajuste de cobrança só desconto, teto 20% para quem não é super admin.
