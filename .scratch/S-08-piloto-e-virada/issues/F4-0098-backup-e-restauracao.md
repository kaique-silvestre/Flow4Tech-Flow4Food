# F4-0098: Backup de produção e teste de restauração

**What to build:** Dump lógico diário, criptografado, para bucket fora do Railway, com retenção e aviso de falha, e teste automático que restaura uma cópia sintética e confere migrações, RLS e cadeia de auditoria. Histórias 18 a 21.

**Blocked by:** None (can start immediately); a cópia real espera o bucket e os segredos do dono

**Touches:** .github/workflows/**, scripts de backup, backend/tests/**, docs/runbooks/backup-e-restauracao.md

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada ou linha de comando contra PostgreSQL real; regras puras em unitário)

**Status:** em andamento (código integrado em `dev-v2`; faltam bucket, segredos, branch padrão e a restauração real, com o dono)

- [ ] Teste de restauração roda local e em workflow agendado, com dados sintéticos e tempo medido (local provado, 12 a 32 s por ciclo; o workflow `restore-test.yml` passou no actionlint mas ainda não rodou no GitHub: marcar após a primeira execução)
- [x] Cópia adulterada ou truncada falha o teste
- [x] Dump criptografado antes de sair; chave de decifrar fora do repositório e do CI
- [ ] Falha da cópia diária avisa; sem os segredos configurados o workflow diz isso e não finge sucesso ("não configurado" provado local com exit 78 e o upload ensaiado contra S3 local; o aviso por issue só tem actionlint, falta uma execução real)
- [ ] Uma restauração real de produção provada, com o dono, antes do piloto
