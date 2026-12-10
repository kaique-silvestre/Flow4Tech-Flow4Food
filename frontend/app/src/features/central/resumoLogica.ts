/** What the day summary says, kept apart from how it is drawn: the words of the sections, the comparisons, the recipient's choice. Who sees what is the server's decision: an absent section is never drawn as zero. */

/** The sections a recipient can choose, in the order the screen draws them (the keys are the server's catalog). */
export const SECOES = [
  {
    chave: "vendas",
    titulo: "Vendas e comparações",
    descricao: "Vendas líquidas, comandas e ticket médio, com a semana anterior.",
  },
  {
    chave: "formas-de-pagamento",
    titulo: "Formas de pagamento",
    descricao: "Quanto entrou por Pix, cartão, dinheiro e outras formas.",
  },
  {
    chave: "cmv",
    titulo: "Custo e CMV",
    descricao: "O custo do que foi vendido. Só aparece para quem pode ver custos.",
  },
  { chave: "caixa", titulo: "Caixa", descricao: "Turnos fechados no dia, valor esperado, contado e diferença." },
  {
    chave: "estoque-critico",
    titulo: "Estoque crítico",
    descricao: "Insumos zerados ou abaixo do mínimo na hora em que o resumo foi feito.",
  },
] as const;

const tituloDaSecao = (chave: string) => SECOES.find((s) => s.chave === chave)?.titulo ?? chave;

export const TODAS_AS_SECOES: readonly string[] = SECOES.map((s) => s.chave);

/** What the day is compared with, in the three wordings the sentence needs (see `mudancaEmPalavras`). */
export const CONTRA_A_SEMANA_PASSADA = {
  semBase: "no mesmo dia da semana passada",
  igual: "ao mesmo dia da semana passada",
  que: "o mesmo dia da semana passada",
} as const;

export const CONTRA_A_MEDIA = {
  semBase: "na média das quatro semanas anteriores",
  igual: "à média das quatro semanas anteriores",
  que: "a média das quatro semanas anteriores",
} as const;

/** The days the server lists (`2026-12-08`), each short enough for a phone ("ter., 8 de dez."); the newest is marked. */
export function opcoesDeDias(dias: readonly string[]): { valor: string; texto: string }[] {
  const formato = new Intl.DateTimeFormat("pt-BR", {
    weekday: "short",
    day: "numeric",
    month: "short",
    timeZone: "UTC",
  });
  return dias.map((d, i) => {
    const [a, m, dia] = d.split("-").map(Number);
    const texto = formato.format(new Date(Date.UTC(a ?? 1970, (m ?? 1) - 1, dia ?? 1)));
    return { valor: d, texto: i === 0 ? `${texto} (mais recente)` : texto };
  });
}

/** When the summary was made, in the unit's reader's locale: "10/12, 02:05". */
export function geradoEmFrase(instante: string): string {
  const data = new Date(instante);
  if (Number.isNaN(data.getTime())) {
    return "";
  }

  return new Intl.DateTimeFormat("pt-BR", {
    day: "2-digit",
    month: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
  }).format(data);
}

/** The sections of the answer that came: an empty list means the reader has nothing to see in this summary. */
export function secoesPresentes(r: {
  vendas?: unknown;
  formasDePagamento?: unknown;
  cmv?: unknown;
  caixa?: unknown;
  estoque?: unknown;
}): string[] {
  return [
    r.vendas != null ? "vendas" : null,
    r.formasDePagamento != null ? "formas-de-pagamento" : null,
    r.cmv != null ? "cmv" : null,
    r.caixa != null ? "caixa" : null,
    r.estoque != null ? "estoque-critico" : null,
  ].filter((s): s is string => s !== null);
}

/** The choice as the server wants it: only known keys, in the catalog's order. */
export function secoesEmOrdem(escolhidas: ReadonlySet<string>): string[] {
  return TODAS_AS_SECOES.filter((s) => escolhidas.has(s));
}

/** The choice of a recipient in one line ("Vendas e comparações, Caixa"), for the list of who receives it. */
export function escolhaEmFrase(secoes: readonly string[]): string {
  const lista = secoesEmOrdem(new Set(secoes)).map(tituloDaSecao);
  return lista.length === 0 ? "Nenhuma seção" : lista.join(", ");
}

export function nomeDaPessoa(nome: string | null | undefined): string {
  return nome?.trim() ? nome : "Pessoa sem nome";
}
