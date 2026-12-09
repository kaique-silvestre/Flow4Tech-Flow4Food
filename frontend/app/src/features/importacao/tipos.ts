import type { TipoDeCadastro } from "./importacao";

export interface Configuracao {
  tipo: TipoDeCadastro;
  permissao: string;
  titulo: string;
  tituloDoResultado: string;
  /** What the sheet carries, in the lead of the screen. */
  descricao: string;
  /** Extra warnings the person must read before building the file. */
  avisos: string[];
  nomeDoModelo: string;
  voltar: { to: "/gestao/clientes" | "/gestao/equipe" | "/gestao/financeiro"; rotulo: string; verRotulo: string };
  consulta: string;
  /** The label of the money the written rows carry; null when the sheet has no money. */
  rotuloDoTotal: string | null;
  substantivo: { um: string; varios: string };
  efeitoDoDesfazer: string;
}

const DINHEIRO =
  "Valores em reais, com vírgula e sem separador de milhar: escreva 1250,00 e não 1.250,00 (o ponto seria lido como decimal). Datas como dd/mm/aaaa.";

export const CONFIGURACOES: Record<TipoDeCadastro, Configuracao> = {
  clientes: {
    tipo: "clientes",
    permissao: "cliente:importar",
    titulo: "Importar clientes",
    tituloDoResultado: "Clientes importados",
    descricao:
      "Traga os clientes do sistema antigo. Você confere tudo antes de valer e a planilha nunca apaga ninguém.",
    avisos: [
      "A coluna consentimento precisa ter “sim” em cada linha: ela registra que o cliente autorizou o uso dos dados (LGPD). Linha sem “sim” é recusada.",
      "O cliente é reconhecido pelo documento ou, na falta dele, pelo telefone. Quem já existe só ganha os contatos que faltavam: nome e dados já cadastrados não mudam.",
    ],
    nomeDoModelo: "modelo-clientes.csv",
    voltar: { to: "/gestao/clientes", rotulo: "Clientes", verRotulo: "Ver os clientes" },
    consulta: "clientes",
    rotuloDoTotal: null,
    substantivo: { um: "cliente", varios: "clientes" },
    efeitoDoDesfazer:
      "Os clientes criados ficam anonimizados (um cliente nunca é apagado) e os contatos completados voltam a ficar em branco. Não é possível se algum deles já tem fiado.",
  },
  comissoes: {
    tipo: "comissoes",
    permissao: "comissao:importar",
    titulo: "Importar comissões em aberto",
    tituloDoResultado: "Comissões importadas",
    descricao:
      "Traga as comissões que a casa ainda deve aos garçons. Elas entram como a pagar na unidade ativa e são pagas como qualquer outra comissão.",
    avisos: [
      "O garçom precisa ser um colaborador ativo, com usuário vinculado, na unidade ativa. Nome que não for encontrado aparece como erro, com a linha.",
      DINHEIRO,
    ],
    nomeDoModelo: "modelo-comissoes.csv",
    voltar: { to: "/gestao/equipe", rotulo: "Equipe e comissões", verRotulo: "Ver as comissões" },
    consulta: "equipe",
    rotuloDoTotal: "Valor das comissões",
    substantivo: { um: "comissão", varios: "comissões" },
    efeitoDoDesfazer:
      "As comissões criadas são excluídas e os valores alterados voltam ao que eram. Não é possível se alguma delas já foi paga.",
  },
  contas: {
    tipo: "contas",
    permissao: "conta-pagar:importar",
    titulo: "Importar contas a pagar",
    tituloDoResultado: "Contas importadas",
    descricao:
      "Traga as contas em aberto do sistema antigo. Elas entram na unidade ativa e vencimento no passado vale: aparecem como atrasadas.",
    avisos: [
      "A conta é reconhecida por fornecedor, documento e vencimento: enviar o mesmo arquivo de novo não duplica nada.",
      DINHEIRO,
    ],
    nomeDoModelo: "modelo-contas-a-pagar.csv",
    voltar: { to: "/gestao/financeiro", rotulo: "Financeiro", verRotulo: "Ver o financeiro" },
    consulta: "financeiro",
    rotuloDoTotal: "Valor das contas",
    substantivo: { um: "conta", varios: "contas" },
    efeitoDoDesfazer:
      "As contas criadas são canceladas e os valores alterados voltam ao que eram. Não é possível se alguma delas já tem pagamento.",
  },
};
