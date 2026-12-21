import type { Falha } from "./api";

export const quando = (iso: string | null | undefined): string =>
  iso ? new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" }) : "—";

/** The sentence for each refusal. A wrong password is said on the password field; the rest at the foot of the window. */
export const mensagemDaFalha: Readonly<Record<Exclude<Falha, "senha">, string>> = {
  reautenticacao: "A confirmação da senha venceu. Digite a senha de novo.",
  "super-protegido": "A conta do super admin é protegida: ninguém a remove nem a rebaixa.",
  "email-em-uso": "Já existe administrador com este e-mail.",
  "ja-desativado": "Esta conta já está desativada.",
  perfil: "Escolha um dos perfis oferecidos.",
  dados: "Confira o nome e o e-mail.",
  inexistente: "Este administrador não existe mais.",
  erro: "Não foi possível concluir. Tente de novo.",
};
