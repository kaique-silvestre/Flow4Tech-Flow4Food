import type { ItemDaPrevia, TipoDeCadastro } from "./importacao";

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
  voltar: {
    to: "/gestao/clientes" | "/gestao/equipe" | "/gestao/financeiro" | "/salao/cardapio";
    rotulo: string;
    verRotulo: string;
  };
  consulta: string;
  /** The label of the money the written rows carry; null when the sheet has no money. */
  rotuloDoTotal: string | null;
  substantivo: { um: string; varios: string };
  efeitoDoDesfazer: string;
  /** Names of the three counts and the "update" badge when the sheet's own words are not "Novos / Atualizados". */
  vocabulario?: { novos: string; atualizados: string; atualiza: string };
  /** Shown above the line list when at least one row overwrites what is stored. */
  avisoDeSubstituicao?: (substituidos: ItemDaPrevia[]) => string;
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
  fichas: {
    tipo: "fichas",
    permissao: "cardapio:ficha-importar",
    titulo: "Importar fichas técnicas",
    tituloDoResultado: "Fichas importadas",
    descricao:
      "Traga as receitas dos produtos: o que cada um leva de insumo e em que quantidade. Você confere tudo antes de valer.",
    avisos: [
      "Cada linha é um insumo de um produto: repita o nome do produto em todas as linhas dele. O produto e o insumo precisam já estar cadastrados, com o mesmo nome.",
      "A ficha da planilha substitui a ficha inteira do produto: o que o produto já tinha e não está na planilha deixa de existir. A prévia avisa quais produtos já têm ficha.",
      "A coluna unidade é opcional. Em branco, vale a unidade em que o insumo é controlado no estoque. Se preencher, use uma unidade que converta para a do insumo (por exemplo g para um insumo em kg).",
      "A quantidade aceita até 3 casas decimais, contadas na unidade do estoque do insumo. Para 0,0125 un ou 0,0125 g, use uma unidade menor ou ajuste o valor: nada é arredondado sozinho.",
      "Use vírgula como separador decimal e não use separador de milhar.",
    ],
    nomeDoModelo: "modelo-fichas-tecnicas.csv",
    voltar: { to: "/salao/cardapio", rotulo: "Cardápio", verRotulo: "Ver o cardápio" },
    consulta: "estoque",
    rotuloDoTotal: null,
    substantivo: { um: "ficha", varios: "fichas" },
    efeitoDoDesfazer:
      "As fichas criadas são removidas e as fichas substituídas voltam a ser as que eram. Não é possível se algum desses produtos já foi vendido depois da importação ou se a ficha foi editada depois.",
    vocabulario: { novos: "Fichas novas", atualizados: "Fichas substituídas", atualiza: "Substitui a ficha" },
    avisoDeSubstituicao: (itens) => {
      const nomes = itens.map((i) => {
        const corte = i.chave.lastIndexOf(" (substitui");
        return corte > 0 ? i.chave.slice(0, corte) : i.chave;
      });
      const mostrados = nomes.slice(0, 5).join(", ");
      const resto = nomes.length > 5 ? ` e mais ${nomes.length - 5}` : "";
      return nomes.length === 1
        ? `1 ficha será substituída: ${mostrados}. A ficha atual do produto deixa de existir.`
        : `${nomes.length} fichas serão substituídas: ${mostrados}${resto}. As fichas atuais desses produtos deixam de existir.`;
    },
  },
};
