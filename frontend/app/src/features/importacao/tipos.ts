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
  /** The long rules, behind a closed "Ver regras" (the history only). */
  regras?: string[];
  nomeDoModelo: string;
  voltar: {
    to:
      | "/gestao/importar"
      | "/gestao/clientes"
      | "/gestao/equipe"
      | "/gestao/financeiro"
      | "/gestao/relatorios"
      | "/salao/cardapio";
    rotulo: string;
    verRotulo: string;
  };
  consulta: string;
  /** The label of the money the written rows carry; null when the sheet has no money. */
  rotuloDoTotal: string | null;
  substantivo: { um: string; varios: string };
  efeitoDoDesfazer: string;
  /** The rule of when an import can be undone, said under the effect. */
  limiteDoDesfazer: string;
  /** Lists the past imports on the screen, each with its undo (the history only). */
  listaDeImportacoes?: boolean;
  /** Served by the bulk engine: mode selector, saved column mapping and background run above the row limit. */
  emMassa?: boolean;
  /** What the counts of a sheet are called; the history counts lines (a day is several), and never updates. */
  contagens: { criados: string; atualizados: string | null; semMudanca: string };
  /** The header of the column that names each row of the preview. */
  registro: string;
  /** Shows how many whole days the sheet brings (the history only). */
  contaDias?: boolean;
  /** The badge of a row that overwrites what is stored, when "Atualiza" is not the sheet's own word. */
  atualiza?: string;
  /** Shown above the line list when at least one row overwrites what is stored. */
  avisoDeSubstituicao?: (substituidos: ItemDaPrevia[]) => string;
}

const CONTAGENS_DE_CADASTRO = { criados: "Novos", atualizados: "Atualizados", semMudanca: "Já estavam iguais" };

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
    limiteDoDesfazer: "Só a importação mais recente pode ser desfeita, e em até 24 horas. É tudo ou nada.",
    contagens: CONTAGENS_DE_CADASTRO,
    registro: "Registro",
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
    limiteDoDesfazer: "Só a importação mais recente pode ser desfeita, e em até 24 horas. É tudo ou nada.",
    contagens: CONTAGENS_DE_CADASTRO,
    registro: "Registro",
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
    limiteDoDesfazer: "Só a importação mais recente pode ser desfeita, e em até 24 horas. É tudo ou nada.",
    contagens: CONTAGENS_DE_CADASTRO,
    registro: "Registro",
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
    limiteDoDesfazer: "Só a importação mais recente pode ser desfeita, e em até 24 horas. É tudo ou nada.",
    contagens: { criados: "Fichas novas", atualizados: "Fichas substituídas", semMudanca: "Já estavam iguais" },
    atualiza: "Substitui a ficha",
    registro: "Registro",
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
  fornecedores: {
    tipo: "fornecedores",
    permissao: "importacao:executar",
    titulo: "Importar fornecedores",
    tituloDoResultado: "Fornecedores importados",
    descricao: "Traga os fornecedores do sistema antigo. Você confere tudo antes de valer.",
    avisos: [
      "O fornecedor é reconhecido pelo CNPJ ou, na falta dele, pelo nome. Escolha acima se a planilha só cria, cria e atualiza ou só atualiza.",
    ],
    nomeDoModelo: "modelo-fornecedores.csv",
    voltar: { to: "/gestao/importar", rotulo: "Importação", verRotulo: "Ver as importações" },
    consulta: "compras",
    rotuloDoTotal: null,
    substantivo: { um: "fornecedor", varios: "fornecedores" },
    efeitoDoDesfazer: "Os fornecedores criados são removidos e os alterados voltam ao que eram.",
    limiteDoDesfazer: "Só a importação mais recente pode ser desfeita, e em até 24 horas. É tudo ou nada.",
    emMassa: true,
    contagens: { criados: "Novos", atualizados: "Atualizados", semMudanca: "Já estavam iguais" },
    registro: "Fornecedor",
  },
  mesas: {
    tipo: "mesas",
    permissao: "importacao:executar",
    titulo: "Importar mesas",
    tituloDoResultado: "Mesas importadas",
    descricao: "Traga as mesas e seus números. Você confere tudo antes de valer.",
    avisos: ["A mesa é reconhecida pelo nome ou número. Escolha acima o modo da importação."],
    nomeDoModelo: "modelo-mesas.csv",
    voltar: { to: "/gestao/importar", rotulo: "Importação", verRotulo: "Ver as importações" },
    consulta: "comandas",
    rotuloDoTotal: null,
    substantivo: { um: "mesa", varios: "mesas" },
    efeitoDoDesfazer:
      "As mesas criadas são removidas e as alteradas voltam ao que eram. Não é possível se alguma mesa está em uso.",
    limiteDoDesfazer: "Só a importação mais recente pode ser desfeita, e em até 24 horas. É tudo ou nada.",
    emMassa: true,
    contagens: { criados: "Novos", atualizados: "Atualizados", semMudanca: "Já estavam iguais" },
    registro: "Mesa",
  },
  "metodos-de-pagamento": {
    tipo: "metodos-de-pagamento",
    permissao: "importacao:executar",
    titulo: "Importar métodos de pagamento",
    tituloDoResultado: "Métodos importados",
    descricao: "Traga os métodos de pagamento personalizados da casa. Você confere tudo antes de valer.",
    avisos: ["O método é reconhecido pelo nome. Escolha acima o modo da importação."],
    nomeDoModelo: "modelo-metodos-de-pagamento.csv",
    voltar: { to: "/gestao/importar", rotulo: "Importação", verRotulo: "Ver as importações" },
    consulta: "pagamentos",
    rotuloDoTotal: null,
    substantivo: { um: "método", varios: "métodos" },
    efeitoDoDesfazer: "Os métodos criados são removidos e os alterados voltam ao que eram.",
    limiteDoDesfazer: "Só a importação mais recente pode ser desfeita, e em até 24 horas. É tudo ou nada.",
    emMassa: true,
    contagens: { criados: "Novos", atualizados: "Atualizados", semMudanca: "Já estavam iguais" },
    registro: "Método",
  },
  "saldos-iniciais": {
    tipo: "saldos-iniciais",
    permissao: "importacao:executar",
    titulo: "Importar saldos iniciais de estoque",
    tituloDoResultado: "Saldos importados",
    descricao: "Traga o saldo de abertura de cada insumo. Você confere tudo antes de valer.",
    avisos: [
      "O insumo precisa já estar cadastrado, com o mesmo nome. O saldo entra no livro do estoque como saldo inicial.",
      "Quantidade com vírgula decimal e sem separador de milhar.",
    ],
    nomeDoModelo: "modelo-saldos-iniciais.csv",
    voltar: { to: "/gestao/importar", rotulo: "Importação", verRotulo: "Ver as importações" },
    consulta: "estoque",
    rotuloDoTotal: null,
    substantivo: { um: "saldo", varios: "saldos" },
    efeitoDoDesfazer:
      "Os saldos lançados são estornados no livro do estoque. Não é possível se o insumo já foi movimentado depois.",
    limiteDoDesfazer: "Só a importação mais recente pode ser desfeita, e em até 24 horas. É tudo ou nada.",
    emMassa: true,
    contagens: { criados: "Novos", atualizados: "Atualizados", semMudanca: "Já estavam iguais" },
    registro: "Insumo",
  },
  historico: {
    tipo: "historico",
    permissao: "relatorio:importar-historico",
    titulo: "Importar histórico de vendas",
    tituloDoResultado: "Histórico importado",
    descricao:
      "Traga os totais de vendas do sistema antigo, dia a dia. Você confere tudo antes de valer, e os números aparecem nos relatórios marcados como sistema antigo.",
    avisos: [
      "Cada dia precisa de uma linha com tipo “dia” e o total vendido nele. As linhas de produto, forma de pagamento e garçom são opcionais.",
      "Cada divisão que você incluir tem de somar exatamente o total do dia, ao centavo. Nada é ajustado por nós.",
      "Só entram dias anteriores a hoje e sem vendas no sistema novo, na unidade que está ativa agora.",
    ],
    regras: [
      "Produto, forma de pagamento (metodo) e garçom são três visões do mesmo total do dia: uma não se soma à outra.",
      "Dia já importado com os mesmos números é ignorado; com outros números, desfaça a importação anterior antes de trocar.",
      "Troque de unidade antes de importar o histórico de outra.",
      "O histórico não cria comandas nem pagamentos. Ele aparece nos relatórios de vendas, identificado como sistema antigo, e não entra no painel, no pico de vendas, nas perdas, no histórico de comandas nem no resumo do dia.",
      DINHEIRO,
    ],
    nomeDoModelo: "modelo-historico-de-vendas.csv",
    voltar: { to: "/gestao/relatorios", rotulo: "Relatórios", verRotulo: "Ver os relatórios" },
    consulta: "relatorios",
    rotuloDoTotal: "Vendas dos dias novos",
    substantivo: { um: "dia", varios: "dias" },
    efeitoDoDesfazer:
      "Os dias importados saem dos relatórios e o total de cada um deixa de aparecer. Nada do sistema novo é alterado.",
    limiteDoDesfazer: "Pode ser desfeita a qualquer momento, mesmo depois de outras importações. É tudo ou nada.",
    listaDeImportacoes: true,
    contagens: { criados: "Linhas novas", atualizados: null, semMudanca: "Linhas que já estavam importadas" },
    registro: "Dia e item",
    contaDias: true,
  },
};
