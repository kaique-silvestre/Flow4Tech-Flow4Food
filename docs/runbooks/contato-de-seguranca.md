# Contato de segurança (F4-0251)

**Situação em 2026-12-20: nada publicado.** Não há `SECURITY.md`, `security.txt` nem página de contato, e o aviso privado de falhas do GitHub não foi conferido. Publicar mexe no front e na configuração do GitHub: ticket próprio, depois que o dono preencher.

## Preencher (só o dono sabe)

| Campo | Valor |
|---|---|
| E-mail de segurança (caixa lida por mais de uma pessoa) | `[PREENCHER]` |
| Quem responde / substituto | `[PREENCHER]` / `[PREENCHER]` |
| Primeira resposta em | `[PREENCHER: dias úteis]` |
| Contato de privacidade (titulares) e encarregado, se houver | `[PREENCHER]` |
| Endereço público do sistema | `[PREENCHER: depende do F4-0084]` |

Use endereço de função, não pessoal: ele fica público.

## Onde publicar

1. **`/.well-known/security.txt`** no endereço público ([RFC 9116](https://www.rfc-editor.org/rfc/rfc9116)): `Contact` e `Expires` são obrigatórios; renove antes de vencer.
   ```
   Contact: mailto:[PREENCHER]
   Expires: [PREENCHER: data ISO 8601, até 1 ano]
   Preferred-Languages: pt-BR, en
   ```
2. **GitHub**: Settings > Advanced Security > Private vulnerability reporting > Enable ([fonte](https://docs.github.com/en/code-security/security-advisories/working-with-repository-security-advisories/configuring-private-vulnerability-reporting-for-a-repository)), porque o repositório é público, e um `SECURITY.md` com o e-mail. Quem administra precisa acompanhar "Security alerts" para ser avisado.
3. **Política de privacidade** ([rascunho](../juridico/politica-de-privacidade.md)) e rodapé do site.

## Quem responde e como

1. Confirme o recebimento no prazo acima, sem discutir se é falha.
2. Há sinal de dado exposto? Abra o [plano de incidentes](incidentes.md) na hora.
3. Reproduza com dados inventados, corrija, avise quem relatou.
4. Pedido de titular (acesso, correção, eliminação) não é incidente. Se o dado é de cliente de restaurante, encaminhe ao restaurante, que decide.

Resposta pronta: "Recebemos seu aviso em `[data]`. Vamos analisar e voltar até `[data]`. Por favor, não acesse dados de outras pessoas nem divulgue antes da correção. Obrigado."
