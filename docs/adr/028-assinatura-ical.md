# 028. Assinatura iCal somente leitura

- Status: proposed
- Date: 2026-12-24

## Context
O dono quer ver a agenda da casa no Google Agenda. O cliente de calendário não tem sessão: só chama uma URL. O link pode vazar.

## Decision
- **Um endereço por pessoa**: token de 256 bits (`RandomNumberGenerator`), mostrado uma única vez; só o SHA-256 fica no banco (`calendario_assinaturas`). Gerar de novo revoga o anterior (um vivo por pessoa); revogar corta o acesso. Criar e revogar gravam auditoria na mesma unidade de trabalho (`calendario:gerar-assinatura-ical`, `calendario:revogar-assinatura-ical`) e exigem `calendario:exportar-ical`.
- **Rota pública** `GET /calendario/ical/{token}`, sem sessão e sem organização no endereço. A organização é achada pelo hash em `calendario_assinatura_hashes` (só ids, sem RLS, sem privilégio para a aplicação, preenchida por gatilho) lida por UMA função `SECURITY DEFINER` mínima (`calendario_ical_localizar`, padrão ADR-005): hash exato entra, ids saem, trabalha sob a RLS da organização achada e recusa rodar dentro de um contexto de organização.
- **Resposta genérica**: token errado, revogado, conta desativada, organização suspensa/bloqueada/encerrada ou pessoa sem a permissão atual dão o mesmo 404 vazio.
- **Permissão relida a cada acesso**: o servidor monta o pedido da pessoa e pergunta ao `IAuthorizationEngine` (`calendario:exportar-ical` e `calendario:ver`, por unidade da pessoa; itens pessoais de outros só com `calendario:ver-de-outros`, a mesma `SoVisiveisAsync` da agenda).
- **Conteúdo**: janela −30/+180 dias, só itens do calendário (nunca as camadas do sistema, que carregam valor), com título e horário; sem descrição, responsáveis, valores nem nomes de clientes. Recorrência expandida em um VEVENT por ocorrência; horários flutuantes (relógio da unidade). RFC 5545: CRLF, dobra em 75 octetos, escape de `\ ; ,` e quebra de linha.
- **Taxa**: por assinatura (depois de achada), 60 acessos por hora em memória; acima disso 429. Token inexistente não ocupa memória.

## Consequences
Quem tem o link lê a agenda da pessoa até a revogação; por isso o valor e o cliente nunca saem. O limite em memória vale por instância.

## Alternatives considered
Organização no endereço (vaza o locador e permite enumeração por organização). Guardar o token em claro (o banco vira segredo). Limite por IP (o cliente de calendário muda de IP).
