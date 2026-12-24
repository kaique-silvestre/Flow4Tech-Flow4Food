# F4-0315: Camada fria: porta, disco e S3-compatível (R2), cifrada por organização

**What to build:** Porta gravar/ler/listar/apagar por chave; implementação em disco (dev e testes) e S3-compatível (R2, decisão 5) por variável de ambiente. Arquivo: JSON Lines gzip, AES-256-GCM com chave por organização derivada da chave mestra (envelope com versão), manifesto com contagem, intervalo de ids e SHA-256 do texto puro e do cifrado. Uma suíte de contrato roda nas duas implementações.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Infrastructure/** (porta `IArmazenamentoFrio`, implementações, cifragem, manifesto), backend/tests/** (suíte de contrato, MinIO via Testcontainers), docs/agents/project.md (variáveis)

**Nature:** objective

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Suíte de contrato verde em disco e em MinIO (classes `*Integration*`)
- [ ] Decifrar com a chave de outra organização falha; arquivo adulterado é recusado
- [ ] Sem credencial, a implementação S3 não sobe e o sistema usa só disco em dev
- [ ] Produção: precisa do bucket e das chaves do R2 (ação do dono)
