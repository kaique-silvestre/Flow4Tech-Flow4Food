# Piloto e virada (Fase 5)

Fatia: S-08
Aberta: 2026-12-19
Fechada: em andamento
Tickets: F4-0247..F4-0272, F4-0098

Status: ready-for-agent. Itens *(proposta)* foram decididos pelo assistente e valem até o dono vetar (divisão em tickets aceita pelo dono em 2026-12-19). Origem: R8 de `06-roadmap.md`, `08-migracao-sistema-atual.md`, S16 a S18 de `03-seguranca.md`, RNF1 a RNF3 de `02b`, T2 a T8 de `07-plano-de-testes.md`.

## Problem Statement
O sistema novo tem as funções que o restaurante usa hoje, mas o dono ainda não pode confiar a casa a ele. Os cadastros continuam no sistema antigo, a produção não tem nenhum backup, ninguém mediu se o salão aguenta o pico, o portão de segurança não foi conferido item a item e não existe um roteiro para o dia da troca nem para voltar atrás. Se algo der errado no meio de um sábado, hoje a resposta seria improvisada.

## Solution
O dono recebe um caminho ensaiado para a troca. Os cadastros e saldos saem do sistema antigo em planilhas, entram pelo importador do produto e são conferidos por um relatório que ele aprova. A produção passa a ter cópia diária fora do provedor, com restauração provada. Testes de carga dizem quanto o sistema aguenta. Cada item do portão de segurança tem evidência ou um risco aceito por escrito. Um roteiro diz o que fazer antes, no dia e depois, com critério claro para voltar ao antigo, e cada perfil da equipe tem um guia curto. Só então a casa opera no sistema novo por um período combinado, e o antigo é desligado com os dados guardados.

## User Stories
Migração
1. Como dono, quero que os cadastros do sistema antigo (categorias, produtos, insumos, fichas técnicas, fornecedores, métodos de pagamento e garçons) cheguem ao novo sem redigitação, para não perder dias nem errar preço.
2. Como dono, quero que só os dados do restaurante real sejam migrados, para não trazer os registros de teste.
3. Como dono, quero importar fichas técnicas por planilha, para que o CMV funcione desde o primeiro dia.
4. Como dono, quero que o estoque inicial entre como movimento de saldo inicial com custo, para que o saldo seja sempre a soma dos movimentos.
5. Como dono, quero que as contas a pagar pendentes e as comissões em aberto entrem como saldos em aberto, para não esquecer dívida.
6. Como dono, quero que compras agendadas ou a receber apareçam no sistema novo, para receber a mercadoria normalmente.
7. Como dono, quero o histórico resumido (totais por dia, produto, método e garçom), para comparar com o passado sem misturar dados antigos às comandas novas.
8. Como dono, quero que o histórico importado apareça identificado como vindo do sistema antigo, para saber a origem do número.
9. Como dono, quero uma lista de pendências (produto sem preço, insumo sem unidade, categoria duplicada), para resolver antes da virada.
10. Como dono, quero um relatório que compare contagens e somas do antigo e do novo, para aprovar a carga com segurança.
11. Como dono, quero que a carga possa ser repetida sem duplicar nada, para ensaiar quantas vezes for preciso.
12. Como operador da migração, quero ler o banco antigo só a partir de uma cópia restaurada e em modo de leitura, para nunca afetar o sistema em uso.
13. Como operador da migração, quero que os dados dos ensaios sejam anonimizados antes de sair do ambiente antigo, para não expor pessoas.
14. Como operador da migração, quero a correspondência entre o identificador antigo e o novo, para reconferir qualquer registro.
15. Como operador, quero criar a organização real, sua unidade e o dono por um comando auditado, para não inserir dados à mão no banco.
16. Como pessoa da equipe, quero receber uma credencial temporária com troca obrigatória, para entrar no primeiro dia sem reaproveitar a senha antiga.
17. Como dono, quero que ninguém receba mais permissão do que tinha, para não ampliar acesso na troca.

Backup e continuidade
18. Como dono, quero cópia diária da produção fora do provedor e criptografada, para não perder a casa se o provedor falhar.
19. Como dono, quero ser avisado se a cópia do dia falhar, para não descobrir no dia da emergência.
20. Como operador, quero um teste automático que restaure uma cópia e confira migrações, RLS e cadeia de auditoria, para saber que ela serve.
21. Como operador, quero saber quanto tempo a restauração leva, para comparar com o objetivo.
22. Como operador, quero subir o sistema em outro provedor a partir de uma cópia, para não ficar preso ao atual.

Segurança
23. Como dono, quero prova de que nenhuma rota entrega dado de outra organização, para confiar no isolamento.
24. Como mantenedor, quero que uma rota nova sem caso de isolamento quebre o CI, para a cobertura não cair com o tempo.
25. Como mantenedor, quero que desligar a proteção de uma tabela em banco descartável deixe a suíte vermelha, para saber que o teste enxerga.
26. Como dono, quero a matriz de permissões dos perfis de fábrica verificada, para saber o que cada função pode fazer.
27. Como operador, quero revogar todas as sessões de um usuário, de uma organização ou de todos, para conter um incidente.
28. Como operador, quero suspender e reativar uma organização, para conter um abuso sem apagar dados.
29. Como operador, quero trocar cada segredo seguindo um roteiro já ensaiado, para agir rápido em caso de vazamento.
30. Como dono, quero um plano de incidentes com responsáveis, prazos e textos prontos, para saber o que fazer e a quem avisar.
31. Como dono, quero ver cada item do portão de segurança com evidência, lacuna ou risco aceito, para decidir a liberação.
32. Como cliente do restaurante, quero uma política de privacidade publicada, para saber como meus dados são usados.

Carga
33. Como garçom, quero lançar itens sem espera no pico, para atender a mesa.
34. Como caixa, quero fechar várias comandas no fim do turno sem lentidão, para liberar os clientes.
35. Como dono, quero que um relatório longo não atrapalhe o salão, para consultar a qualquer hora.
36. Como mantenedor, quero dados de volume realistas e repetíveis, para comparar medições.
37. Como mantenedor, quero saber em que carga o sistema passa da meta, para conhecer a folga antes do segundo cliente.

Virada
38. Como dono, quero um roteiro com horário, passo, responsável e verificação, para a troca não depender de memória.
39. Como dono, quero um ponto de não retorno e um critério de volta explícitos, para decidir sem pânico.
40. Como dono, quero exportar as vendas feitas no novo, para lançá-las no antigo se precisar voltar.
41. Como dono, quero o antigo disponível só para consulta durante o piloto, para conferir sem lançar em dobro.
42. Como dono, quero registrar cada problema do piloto com gravidade e solução, para decidir se o período foi aprovado.
43. Como dono, quero o antigo desligado só depois da cópia final verificada, para não perder o passado.

Treinamento
44. Como garçom, quero um guia curto no celular para abrir comanda, lançar, dividir e pedir a conta, para aprender em minutos.
45. Como caixa, quero um guia para abrir, receber, estornar, sangrar e fechar, para não errar no dinheiro.
46. Como gerente, estoquista ou financeiro, quero o guia da minha função, para não ler o que não uso.
47. Como equipe, quero saber o que fazer se a internet cair, para continuar atendendo.
48. Como dono, quero um ensaio guiado em ambiente de teste, para a equipe praticar sem tocar em dado real.

## Implementation Decisions
- **O portão vem antes do piloto.** Nenhum dado real entra em produção sem backup diário e restauração provada: isso aciona o gatilho de reavaliação já escrito no F4-0098.
- **Extrator descartável, fora do produto.** Lê a cópia restaurada do banco antigo em modo de leitura, filtra o tenant 4 e gera as planilhas dos importadores, o histórico resumido e a lista de pendências. É desenvolvido contra um banco sintético com o esquema antigo, então não espera a exportação. O branch antigo é só consultado, nunca alterado.
- **A carga usa o importador do produto.** Cardápio, insumos, fornecedores, saldos iniciais, clientes, comissões em aberto e contas a pagar já têm importador. Faltam **fichas técnicas** e **histórico resumido**, criados aqui no mesmo padrão (modelo, prévia, confirmação, reenvio sem duplicar). Métodos de pagamento, colaboradores e compras em aberto são poucos registros: entram pelas telas, com uma lista gerada pelo extrator. *(proposta)*
- **Histórico: opção B (decisão do dono, 2026-11-01).** Os agregados ficam em estrutura própria do módulo Relatorios, marcados como legado, nunca nas tabelas operacionais nem na cadeia de auditoria como vendas. Reconstruir a base de leitura a partir dos eventos não os apaga.
- **Conferência em duas partes.** Contagens e somas dos cadastros e saldos nesta fatia; totais dos relatórios no F4-0238, que segue `blocked` até a exportação chegar.
- **Console de operação *(proposta)*.** Criar organização, revogar sessões (usuário, organização, todos) e suspender ou reativar organização são comandos de operador executados no servidor, com credencial própria e trilha de auditoria. Não há rota HTTP nem tela: a Control Tower é a Fase 6 e reaproveita os mesmos serviços de Application. Organização suspensa tem a decisão tomada no servidor, em cada requisição.
- **Credenciais:** os hashes antigos não são migrados; cada pessoa recebe credencial temporária com troca obrigatória. Perfis antigos são mapeados à mão para os perfis de fábrica.
- **Isolamento por contrato:** um gerador lê o OpenAPI e monta, para cada rota de organização, a chamada de A com identificador de B. Rota global exige justificativa declarada. O relatório mostra cobertas e total, e o CI falha abaixo de 100%. Ele complementa os cenários de duas organizações que já existem.
- **Backup: opção B do runbook *(proposta, depende do dono)*.** Dump lógico diário, criptografado, para bucket fora do Railway, com retenção e aviso de falha. A chave de decifrar nunca fica no repositório nem no CI. O teste de restauração automático usa banco sintético, não dado real.
- **Objetivos:** perda máxima de 24 h na fase inicial. Os documentos divergem no tempo de restauração (1 h em `02b`, 4 h no runbook); adota-se 4 h no piloto e mede-se o valor real. *(proposta)*
- **Carga:** gerador de volume determinístico e cenários k6 (pico do salão, fechamento do turno, relatório longo durante o pico, importação grande). Passa com p95 dentro de `02b`: lançar item abaixo de 300 ms, abrir comanda e pagar abaixo de 500 ms, relatório do dia abaixo de 3 s, sem erro e sem crescimento da fila do outbox. Roda em contêineres locais com recursos limitados, nunca em produção, e sob demanda, fora do CI de cada push. *(proposta)*
- **Escala medida:** o alvo obrigatório é uma casa com 1.500 comandas por dia ao lado de outras duas organizações. As 1.000 organizações de RNF1 são projetadas a partir da medição, não simuladas. *(proposta)*
- **Reversão:** janela de 3 dias. Voltar é reabrir o antigo e digitar as vendas do período a partir da exportação de comandas e pagamentos. *(proposta)*
- **Guias** em texto curto por perfil, com telas do ambiente de demonstração, sem dado real. Textos jurídicos são rascunhos e só são publicados após revisão por advogado.
- **Regras gerais:** rota nova segue sessão, permissão, auditoria na mesma unidade de trabalho, contrato regenerado e catálogos atualizados. Migrações só em arquivo novo, com RLS.

## Testing Decisions
- **Seam principal:** a rota HTTP autenticada contra PostgreSQL real, já existente. Cobre importadores, histórico resumido, organização suspensa e o gerador de isolamento.
- **Um seam novo:** a linha de comando dos consoles (operação, extrator, conferência), executada contra PostgreSQL real e verificada pelo resultado no banco, pelos arquivos gerados e pelo código de saída. O padrão é o do migrador.
- **Um bom teste** observa o efeito externo: planilha aceita pela prévia do importador, sessão revogada recusada na chamada seguinte, soma igual ao centavo.
- **Migração de ponta a ponta:** banco antigo sintético, extrator, importadores e conferência com diferença zero, rodando duas vezes sem duplicar. Uma divergência plantada tem de aparecer no relatório.
- **Sanidade:** RLS desligada em banco descartável deixa a suíte de isolamento vermelha; cópia adulterada ou truncada falha no teste de restauração.
- **Carga** não é teste de CI: gera relatório versionado com máquina, commit, volume e p95.
- **Roteiros** (virada, reversão, troca de segredos, incidente) são provados por ensaio em `staging`, com data, duração e desvios registrados.
- **Prior art:** cenários de duas organizações, testes de arquitetura de rota e permissão, testes de isolamento, verificador da cadeia de auditoria, testes dos importadores, seed do e2e.

## Out of Scope
Telas da Control Tower, planos, cobrança e impersonação (Fase 6); financeiro completo e exportação para contador (Fase 7); migração total das comandas antigas (opção C); migração dos tenants 1, 2 e 3; migração de senhas; 2FA; particionamento e arquivamento frio; segunda instância da API e rate limit compartilhado (F4-0096), salvo se a carga mostrar necessidade; troca definitiva de provedor; alterações no sistema antigo além de colocá-lo em somente leitura e desligá-lo.

## Further Notes
- **Depende do dono:** exportação do tenant 4; hospedagem do front e domínio (F4-0084); bucket e segredos do backup (F4-0098); contratar, adiar ou dispensar o teste de invasão externo; quantas pessoas e perfis existem hoje; contagem física do estoque na véspera; data da virada e duração do piloto; revisão jurídica dos textos.
- **Sem a exportação** andam segurança, backup, carga, importadores, extrator com dados sintéticos, roteiros e guias. Esperam por ela o ensaio com dados reais, a conferência final e o piloto.
- **Tickets já abertos que entram no caminho:** F4-0083 (proteção de branch), F4-0084 e F4-0108 (hospedagem do front), F4-0095 (CSP), F4-0098 (backup), F4-0238 (conferência dos relatórios). Mantêm o ID.
- **Fechamentos pendentes:** F4-0158 (Fase 2) e F4-0210 (Fase 3) precisam de aprovação do dono antes do piloto.
- O teste de invasão externo é exigido antes do primeiro cliente pagante (S17 e S18). Adiá-lo para depois do piloto na própria casa é possível, como risco aceito por escrito.
