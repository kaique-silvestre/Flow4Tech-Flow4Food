# F4-0319: Restauração de mês arquivado e detalhe antigo sob pedido

**What to build:** Pedido auditado pelo dono no app (`dados:restaurar-arquivo`) ou pelo suporte na Control Tower (decisão 6); job lê, confere hash, reinsere com os mesmos ids sob RLS, marca restaurado por 30 dias e a rotina arquiva de novo depois (sem arquivo novo se nada mudou). Idempotente; aviso ao dono. Detalhe de período arquivado em relatório vira pedido assíncrono que restaura e avisa. Histórias 80 e 81.

**Blocked by:** F4-0318

**Touches:** backend/src/Infrastructure/** (restauração), backend/src/Api/** (app e control), backend/src/Plataforma/** (ação do suporte), frontend/app/src/** e frontend/control/src/** (pedido e situação)

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Restaurar devolve cada linha idêntica (mesmo id e conteúdo); repetir não duplica
- [ ] Arquivo adulterado recusado sem inserir nada
- [ ] Restaurar só a própria organização; suporte só com permissão e escopo
- [ ] Rearquivar após o prazo não gera arquivo novo quando nada mudou
