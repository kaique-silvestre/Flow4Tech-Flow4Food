# F4-0312: Assinatura iCal somente leitura

**What to build:** Endereço por pessoa com token de 256 bits guardado como hash, revogável e regenerável (`calendario:exportar-ical`, auditado). Rota pública sem sessão: acha a pessoa pelo hash (padrão ADR-005), relê as permissões atuais, devolve `.ics` RFC 5545 da janela −30/+180 dias, sem valores nem nomes de clientes, com taxa limitada por token. Histórias 66 a 68. ADR curto do iCal.

**Blocked by:** F4-0310

**Touches:** backend/src/Calendario/**, backend/src/Api/CalendarioEndpoints*, backend/migrations (nova, função SECURITY DEFINER mínima), frontend/app/src/features/agenda/**

**Nature:** mixed

**tdd-scope:** required

**Status:** ready-for-agent

- [ ] Token errado, revogado, conta desativada e organização suspensa dão a mesma resposta genérica
- [ ] Permissão removida some do feed no acesso seguinte
- [ ] Feed sem valor nem nome de cliente; recorrência expandida certa (FsCheck)
- [ ] Função nova na lista do teste de arquitetura; não lê fora da organização da pessoa
