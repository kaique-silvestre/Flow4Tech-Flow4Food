base: dev-v2 @ de826d68
mode: auto   max_parallel: 1 (worktree.sh ausente; migracoes numeradas em sequencia; uma rodada de integracao por vez)
wave: 1
order: 0297 0298 0305 0308 0309 0310 0315 0299 0307 0312 0313 0314 0317 0320 0300 0301 0318 0302 0304 0319 0303 0306 0311 0316 0321
tickets:
- 0297 · done
- 0298 · done
- 0305 · done
- 0308 · done
- 0309 · done
- 0310 · done
- 0315 · done
- 0299 · running (wt ../Flow4Tech-F4-0299; retomado apos queda de rede)
- 0307 · running (wt ../Flow4Tech-F4-0307; retomado apos queda de rede)
- 0312 · running (wt ../Flow4Tech-F4-0312; retomado apos queda de rede)
- 0313 · pending
- 0314 · pending
- 0317 · pending
- 0320 · pending
- 0300 · pending
- 0301 · pending
- 0318 · pending
- 0302 · pending
- 0304 · pending
- 0319 · pending
- 0303 · pending
- 0306 · pending
- 0311 · pending
- 0316 · pending
- 0321 · pending
lessons: 0

regras do dono: sem CI/suite completa por ticket (so no 0321); testes so da area; simplicidade e velocidade; reviewers so bloqueiam por defeito real; 1 rodada de integracao por vez.

max_parallel agora: 3 (ordem do dono). Worktrees em .claude/worktrees/F4-NNNN (F4-0335; movidas em 2026-12-26). Blocos de migracao (10 por ticket):
- 0297: 0411-0419
- 0298: 0420-0429
- 0305: 0430-0439
- 0308: 0440-0449
- 0309: 0450-0459
- 0310: 0460-0469
- 0315: 0470-0479
- 0299: 0480-0489
- 0307: 0490-0499
- 0312: 0500-0509
- 0313: 0510-0519
- 0314: 0520-0529
- 0317: 0530-0539
- 0320: 0540-0549
- 0300: 0550-0559
- 0301: 0560-0569
- 0318: 0570-0579
- 0302: 0580-0589
- 0304: 0590-0599
- 0319: 0600-0609
- 0303: 0610-0619
- 0306: 0620-0629
- 0311: 0630-0639
- 0316: 0640-0649
- 0321: 0650-0659
STATUS: 0297 done 39be97bf (rounds 1, PASS WITH RISKS: desativar ultima categoria de despesa quebra consumidor compra.recebida - ver ContasDeCompras.cs:50). 0298 review. 0305 impl. 0308 impl (wt).
STATUS: 0298 done (ff, PASS WITH RISKS: motor no Kernel/Importacao). 0309 impl (wt).
STATUS: 0309 done (ff, risk: contagens via /estoque/contagens exige permissao de estoque). 0297 fix commit dce1b8b0. 0308 rebase conflito sendo resolvido. 0310, 0315 impl (wt).
STATUS: 0308 done (ff).
STATUS: 0315 done (ff, PASS). 0305 front, 0299 backend, 0310 backend em andamento.
STATUS: 0305 done (ff, PASS WITH RISKS: aviso a quem nao age mostra valor (opt-in); candidatos por conta a cada rodada). Proximos: 0307,0314,0317 (dependem 0305) etc.
STATUS: 0310 done (ff, PASS). 0312 impl (wt, bloco 0500). 0299, 0307 em andamento.
STATUS: 0307 done (ff, PASS WITH RISKS: Relatorios le estoque_movimentos por SQL cru). 0299 front, 0312 testes pendentes.
STATUS: 0299 done (ff, PASS WITH RISKS: DivergentesAsync sem uso; saldo negativo permitido). Isolamento corrigido para 0305/0307/0310. 0312 testes, 0313, 0314 em andamento. Proximos: 0300,0301 (dep 0299), 0317, 0320.
STATUS: 0314 done (ff, PASS WITH RISKS: so lista contas-a-pagar). 0312, 0313 em andamento. proximos: 0300,0301,0317,0320.
STATUS: 0313 done (ff, 1 round de fix BLOCK permissao do modulo). 0301 commitado na wt, aguardando rebase. 0312 pendente de testes.
STATUS: 0301 done (ff, PASS WITH RISKS: abas receber/metodos exigem conta-pagar:ver). 0312 testes, 0317, 0300 em andamento. Proximos: 0302,0304 (dep 0301), 0318 (dep 0317), 0320, 0319.
STATUS: 0300 done (ff, PASS WITH RISKS: sangria sem transferencia, fiado so dinheiro, pendentes sem reprocesso). 0312 finalizando, 0317 front, 0302 wt criada.
STATUS: 0312 done (ff, PASS WITH RISKS: rate limit em memoria). 0317 aguardando fix isolamento + review; 0302 backend em andamento.
STATUS: 0317 done (ff, PASS WITH RISKS: doc plataforma.md e axe pendentes p/ 0321). 0302 e 0304 backend em andamento. proximos: 0318 (0307,0315,0317 ok), 0320, 0303(0301,0302), 0306, 0311, 0316, 0319.
STATUS: 0302 done (ff, PASS WITH RISKS: duplo clique em recebimento parcial de avulsa). 0304, 0318, 0320 em andamento. Proximos: 0303 (0301,0302 ok), 0306, 0311, 0319 (apos 0318), 0316 (apos 0303,0304), 0321.
STATUS: 0320 done (ff, PASS WITH RISKS: fix de mes aberto/trilha viva aplicado, testes novos NAO confirmados pelo agente -> rodar AuditColdCopyIntegrationTests no 0321). 0318 fix em andamento, 0304 front, 0303 backend.
STATUS 0318 done f7403188 (commit hook dotnet format took 90 min under load; isolation suite unconfirmed, run in 0321)
STATUS 0306 impl start (migrations 0620-0629, ADR>=039); 0319 impl start (0630-0639); 0311 (0640-0649); 0316 (0650-0659)
STATUS 0304 done 83e3489f (risk: contas_pagar.competencia not writable by any route)
STATUS 0303 reviewed PASS WITH RISKS/PASS, committing
STATUS 0303 done 84cd98c7
STATUS 2026-12-26 retomado: 0306 (testes que faltam + review), 0319 front, 0316 em andamento; 0311 entra quando vagar; depois 0321
STATUS 0319 front pronto, permissao/prefixos corrigidos; em teste + review codigo e design. 0311, 0316, 0306 com implementers. Fase 9 (F4-0323) autorizada para a proxima vaga; nao integrar no dev-v2 durante o 0321. App do dono rodando em 5173/8080 (compose flow4tech-flow4food)
STATUS 0319 review codigo PASS WITH RISKS; Fix 1 em andamento (7 fps); design review pendente
STATUS 0319 design review PASS (notas de texto/quebra em 390)
