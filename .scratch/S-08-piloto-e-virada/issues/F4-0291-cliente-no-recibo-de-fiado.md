# F4-0291: Nome do cliente nas linhas do recibo de fiado

**What to build:** O recibo de um pagamento em fiado mostra o nome do cliente que ficou devendo. Só o nome: sem CPF nem telefone. Decisão do dono em 2026-12-22.

**Blocked by:** None

**Touches:** backend/src/Pagamentos/**, frontend/app/**, backend/tests/**

**Nature:** mixed

**tdd-scope:** required (seam: comprovante pela rota autenticada)

**Status:** ready-for-agent

- [ ] Linha de fiado do recibo traz o nome do cliente
- [ ] Nenhum outro dado pessoal no recibo
- [ ] Teste do caso permitido e de outra organização
