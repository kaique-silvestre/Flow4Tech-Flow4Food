# Política de privacidade

> **RASCUNHO. Sem valor jurídico até a revisão por advogado. Não publicar.** F4-0251, 2026-12-20. Baseado no que o código guarda hoje. Campos `[PREENCHER]` dependem do dono.

## 1. Quem somos

`[PREENCHER: razão social, CNPJ, endereço]` oferece um sistema de gestão para bares e restaurantes. Contato de privacidade: `[PREENCHER]`. Encarregado: `[PREENCHER, ou "não indicado: agente de pequeno porte", se o advogado confirmar]`.

## 2. Você é cliente de um restaurante?

O restaurante decide por que e como usa seus dados: ele é o **controlador**. Nós guardamos e processamos em nome dele, como **operador**. Peça acesso, correção ou eliminação ao restaurante; se escrever para nós, encaminharemos o pedido.

## 3. Você usa o sistema para trabalhar?

Para os dados da sua conta e da segurança do acesso, `[A CONFIRMAR pelo advogado: somos controlador, operador ou os dois]`.

## 4. Que dados o sistema guarda

| De quem | Dados | Para quê | Base legal (a confirmar) |
|---|---|---|---|
| Clientes do restaurante | nome; telefone, e-mail e CPF/CNPJ opcionais; registro do consentimento (data, finalidade, versão, quem registrou, retirada); comandas, fiado e vouchers ligados ao cadastro | atendimento: reserva, fiado, aviso de pedido pronto e contato sobre a conta | consentimento (art. 7º, I); fiado: contrato (art. 7º, V) |
| Quem faz reserva | nome, telefone opcional, horário, número de pessoas, observação | reservar a mesa | contrato (art. 7º, V) |
| Pessoas da equipe com conta | nome, e-mail ou usuário, perfil, unidades, senha (só o hash), vínculo com Google se usado | entrar e trabalhar | contrato (art. 7º, V) ou legítimo interesse (IX) |
| Pessoas da equipe sem conta | nome, função, telefone opcional, comissões | escala e comissão | idem |
| Pessoas convidadas | nome, e-mail | enviar e aceitar o convite | idem |
| Fornecedores e pagamentos | nome, CNPJ, telefone, e-mail; notas fiscais em XML; anexos em PDF ou imagem, que podem trazer dados de pessoas | compras e contas a pagar | obrigação legal (art. 7º, II) e contrato |
| Quem acessa | endereço IP, navegador/aparelho, data e hora, redes e aparelhos já usados | segurança e aviso de acesso novo | legítimo interesse (IX); ver seção 7 |
| Ações no sistema | quem fez, o quê, quando (auditoria que o sistema não altera) | segurança e prestação de contas | legítimo interesse (IX) |

Campos de texto livre (observações, motivos, nome dado à comanda) podem conter o que a equipe escrever. A orientação é não registrar ali dados de saúde nem outros dados sensíveis.

**O que não guardamos:** número de cartão ou senha de banco; o sistema só registra o método e o valor do pagamento. Não há rastreador de publicidade nem de análise de uso.

## 5. Cookies e dados no aparelho

- Cookie `__Host-f4t_refresh`: mantém a pessoa conectada. Necessário.
- Cookie `__Host-f4t_oidc`: só durante a entrada com Google, até 10 minutos. Necessário.
- Armazenamento do navegador: código da organização, tema e preferências de tela, opções do cardápio e lançamentos que esperam a internet voltar.

## 6. Com quem compartilhamos

| Empresa | Para quê | Situação hoje |
|---|---|---|
| Railway | servidor da aplicação e banco de dados, **nos Estados Unidos** (Virgínia) | em uso |
| Vercel | páginas do sistema; as chamadas com dados passam por ela até a API | `[A CONFIRMAR: hospedagem do front em decisão, F4-0084]` |
| Google | entrar com a conta Google | só se o restaurante e a pessoa usarem |
| Have I Been Pwned | conferir senha vazada; recebe só 5 caracteres de um código derivado dela | desligado por padrão |
| Provedor de e-mail | convites, recuperação e avisos | nenhum contratado |
| Guarda de cópias de segurança e GitHub (que executa a cópia) | backup cifrado | não ativado |

Não vendemos dados. Podemos entregar dados por ordem legal.

**Transferência internacional.** Os dados ficam fora do Brasil. A LGPD exige uma das bases do art. 33; `[A CONFIRMAR: cláusulas-padrão da Resolução CD/ANPD 19/2024 firmadas com cada empresa]`.

## 7. Por quanto tempo

- **Hoje o sistema não apaga dados sozinho por prazo.** `[PREENCHER: prazos, com o advogado.]`
- Cadastro de cliente: até o restaurante anonimizar. Apagamos nome, telefone, e-mail e documento do cadastro; comandas e valores ficam sem esses dados do cadastro. Quem tem fiado em aberto precisa quitar antes.
- A anonimização não alcança reservas, textos livres nem arquivos anexados: esses pedidos são tratados caso a caso.
- Registros de acesso: o Marco Civil exige ao menos 6 meses de guarda de quem explora aplicação com fins econômicos (art. 15).
- Auditoria e dados fiscais: `[PREENCHER]`.

## 8. Seus direitos

Confirmação e acesso; correção; anonimização, bloqueio ou eliminação do que for desnecessário ou irregular; portabilidade; eliminação do que foi tratado com consentimento, salvo exceções legais; saber com quem compartilhamos; saber o que acontece se não consentir; retirar o consentimento; e reclamar à ANPD (LGPD, art. 18). Declaração completa de acesso: até 15 dias do pedido (art. 19, II).

Peça em `[PREENCHER: contato]`. Podemos pedir confirmação de identidade.

## 9. Segurança

Dados de cada organização separados no banco; senhas guardadas só como hash; acesso por perfil; telefone, e-mail e documento de clientes mascarados para quem não tem permissão; registro de alterações encadeado, feito para permitir descobrir adulteração (a cadeia é gravada; a verificação de rotina **ainda não está ativa**). Nenhum sistema é infalível: se um incidente trouxer risco ou dano relevante, as pessoas e a ANPD serão avisadas no prazo legal.

`[DECISÃO DO DONO: hoje não há cópia de segurança em produção. Este texto não pode sugerir que há.]`

## 10. Crianças e adolescentes

O sistema não é dirigido a eles e não pergunta idade.

## 11. Mudanças

Publicaremos a nova versão com a data. Versão: `[PREENCHER]`. Em vigor desde: `[PREENCHER]`.

## Perguntas para o advogado

1. Somos operador, controlador ou controlador conjunto em cada linha da seção 4?
2. As bases legais estão certas? O consentimento é mesmo a base para reserva e fiado, ou contrato?
3. O texto que o balcão lê ("Atendimento: reserva, fiado, aviso de pedido pronto e contato sobre a conta") basta como consentimento específico (art. 8º)?
4. Enquadramos como agente de pequeno porte (Res. 2/2022, arts. 2º e 3º)? Precisamos de encarregado?
5. Que prazo de guarda vale para cada categoria, inclusive IP, auditoria e fiado?
6. Anonimizar só o cadastro atende ao pedido de eliminação, com o nome ainda em reservas e textos livres?
7. Como firmar as cláusulas-padrão da Res. 19/2024 com Railway e Vercel, cujos contratos não citam a LGPD?
8. É preciso relatório de impacto?

## Fontes (conferidas em 2026-12-20)

[LGPD, Lei 13.709/2018](https://www.planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/l13709.htm), arts. 7º, 8º, 18, 19, 33, 41 e 48 · [Marco Civil, Lei 12.965/2014](https://www.planalto.gov.br/ccivil_03/_ato2011-2014/2014/lei/l12965.htm), art. 15 · [Res. CD/ANPD 2/2022](https://www.gov.br/anpd/pt-br/acesso-a-informacao/institucional/atos-normativos/regulamentacoes_anpd/resolucao-cd-anpd-no-2-de-27-de-janeiro-de-2022) · [Res. CD/ANPD 19/2024](https://www.gov.br/anpd/pt-br/acesso-a-informacao/institucional/atos-normativos/regulamentacoes_anpd/resolucao-cd-anpd-no-19-de-23-de-agosto-de-2024)
