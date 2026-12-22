# Acordo de tratamento de dados pessoais

> **RASCUNHO. Sem valor jurídico até a revisão por advogado. Não assinar.** F4-0251, 2026-12-20. Campos `[PREENCHER]` dependem do dono.

Entre o **cliente** (restaurante, controlador) e `[PREENCHER: razão social, CNPJ]` (**operador**). Complementa os [termos de uso](termos-de-uso.md).

## 1. Objeto

| Item | Conteúdo |
|---|---|
| Finalidade | operar o sistema de gestão contratado |
| Titulares | clientes do restaurante, quem reserva, equipe, contatos de fornecedores |
| Dados | identificação e contato; CPF/CNPJ opcional; consumo, fiado e vouchers; função e comissões; conta, IP e aparelho de quem acessa; conteúdo de notas, anexos e textos livres |
| Dados sensíveis | não previstos; o cliente não deve lançá-los em texto livre |
| Duração | a do contrato, mais a devolução e a eliminação da cláusula 9 |

## 2. Instruções

Tratamos os dados só para prestar o serviço e conforme as instruções do cliente (LGPD, art. 39): este acordo, os termos e o uso normal do sistema. Avisamos se uma instrução parecer ilegal. Cada parte mantém o registro de suas operações (art. 37).

## 3. Cliente

Escolhe a base legal, informa os titulares, obtém e registra o consentimento quando preciso, define os perfis da equipe e responde aos titulares.

## 4. Segurança (art. 46)

Medidas em uso: separação por organização imposta pelo banco; acesso por perfil e limite; senha guardada só como hash, com bloqueio de tentativas; sessão revogável na hora; credencial do sistema sem poder de administrador do banco; mascaramento de contatos; auditoria encadeada (a cadeia é gravada; a verificação de rotina **ainda não está ativa**); HTTPS `[A CONFIRMAR no endereço final]`.

Limites que o cliente precisa conhecer: **não há cópia de segurança em produção hoje** `[rever quando o F4-0098 for ativado]`; a credencial de administração do banco, restrita ao operador, alcança todas as organizações; a auditoria registra mudanças, não cada leitura.

Quem trabalha para nós e acessa dados assume dever de sigilo: `[PREENCHER: instrumento]`.

## 5. Suboperadores

O cliente autoriza os da tabela. Novos ou trocados: aviso de `[PREENCHER: dias]`, com direito de se opor. Os contratos de Railway e Vercel definem seus próprios prazos de aviso.

| Suboperador | Serviço | Local | Situação |
|---|---|---|---|
| Railway ([contrato de dados](https://railway.com/legal/dpa), [suboperadores](https://trust.railway.com/item/subprocessors)) | aplicação, banco e logs | EUA (aplicação na Virgínia; local dos logs `[A CONFIRMAR]`) | em uso |
| Vercel ([contrato de dados](https://vercel.com/legal/dpa)) | páginas e repasse das chamadas | EUA e outros | `[A CONFIRMAR: F4-0084]` |
| Google | login opcional | `[A CONFIRMAR]` | só se usado |
| `[PREENCHER]`: bucket de backup, e-mail; GitHub (executa o backup) | cópia cifrada; mensagens | `[PREENCHER]` | não ativos |

## 6. Transferência internacional

Os dados saem do Brasil. Base: art. 33, II, "b" da LGPD, com as **cláusulas-padrão do Anexo II da Resolução CD/ANPD 19/2024**, adotadas por inteiro e sem alteração (art. 16), como anexo `[PENDENTE: anexar e firmar com os suboperadores]`. O prazo de 12 meses para incorporá-las (art. 2º, parágrafo único, da Resolução, publicada em 23/08/2024) já passou. Os contratos públicos de Railway e Vercel usam as cláusulas da União Europeia e não citam o Brasil: não bastam por si só `[A CONFIRMAR]`.

## 7. Direitos dos titulares

Pedido que chegar a nós é encaminhado em até `[PREENCHER: dias úteis]`. Ajudamos o cliente a responder. No sistema ele corrige o cadastro, retira o consentimento e anonimiza. A anonimização não alcança reservas, textos livres e anexos; esses casos são tratados por pedido.

## 8. Incidentes

Avisamos o cliente sem demora injustificada, em até `[PREENCHER: horas; proposta 24]` de sabermos que os dados dele foram afetados, com o que a comunicação exige (Resolução CD/ANPD 15/2024, arts. 6º e 9º) e completamos depois. Comunicar à ANPD e aos titulares em 3 dias úteis cabe ao controlador. Ajudamos e não falamos em nome dele sem autorização.

## 9. Fim do contrato

À escolha do cliente, devolvemos ou eliminamos os dados em `[PREENCHER: dias]`, salvo guarda legal (art. 16). `[ATENÇÃO: não há hoje ferramenta para exportar ou eliminar uma organização inteira.]`

## 10. Verificação e responsabilidade

Respondemos por escrito a perguntas razoáveis de segurança `[PREENCHER: frequência]`. O operador responde solidariamente quando descumpre a lei ou as instruções lícitas do controlador (art. 42, §1º, I). `[PREENCHER com o advogado: limites entre as partes.]`

Assinaturas: `[PREENCHER]`.

## Perguntas para o advogado

1. As cláusulas-padrão da Res. 19/2024 podem ser firmadas só entre nós e o cliente, ou cada suboperador estrangeiro precisa assinar? E se ele recusar?
2. Outra base do art. 33 serve (por exemplo, o inciso IX)?
3. Em que tratamentos deixamos de ser operador (segurança, IP, auditoria, suporte)?
4. Que prazo de aviso de incidente é defensável? Railway e Vercel só prometem "sem demora injustificada".
5. Nosso texto pode admitir a falta de backup, ou o risco não pode ser repassado ao cliente?
6. O registro de operações (art. 37) pode ser o simplificado da Res. 2/2022, art. 9º?
7. Como tratar anonimização pedida com fiado em aberto (o sistema recusa até quitar)?

## Fontes (conferidas em 2026-12-20)

[LGPD](https://www.planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/l13709.htm), arts. 16, 33, 37, 39, 42, 46 e 48 · [Res. 15/2024](https://bibliotecadigital.mj.gov.br/bitstream/1/12879/2/RES_ANPD_2024_15.html) · [Res. 19/2024](https://www.gov.br/anpd/pt-br/acesso-a-informacao/institucional/atos-normativos/regulamentacoes_anpd/resolucao-cd-anpd-no-19-de-23-de-agosto-de-2024) · [Res. 2/2022](https://www.gov.br/anpd/pt-br/acesso-a-informacao/institucional/atos-normativos/regulamentacoes_anpd/resolucao-cd-anpd-no-2-de-27-de-janeiro-de-2022)
