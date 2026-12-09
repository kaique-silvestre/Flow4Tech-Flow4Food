/** Pure rules of the sales screen: wording of the keys the server sends, names of operators, who is what in the list. */

const ROTULOS_DE_METODO: Readonly<Record<string, string>> = {
  dinheiro: "Dinheiro",
  pix: "Pix",
  credito: "Crédito",
  debito: "Débito",
  fiado: "Fiado",
  "vale-refeicao": "Vale-refeição",
};

/** The method key (`vale-refeicao`) in words; an unknown key is spelled out, never hidden. */
export function rotuloDoMetodo(chave: string): string {
  const conhecido = ROTULOS_DE_METODO[chave];
  if (conhecido) {
    return conhecido;
  }

  const solto = chave.replaceAll(/[-_]+/g, " ").trim();
  return solto.charAt(0).toUpperCase() + solto.slice(1);
}

export const ESTADOS = ["aberta", "fechada", "cancelada"] as const;
export type EstadoDaComanda = (typeof ESTADOS)[number];

export const ROTULO_DO_ESTADO: Readonly<Record<EstadoDaComanda, string>> = {
  aberta: "Aberta",
  fechada: "Fechada",
  cancelada: "Cancelada",
};

export const TOM_DO_ESTADO = { aberta: "warning", fechada: "success", cancelada: "neutral" } as const;

export function estadoConhecido(estado: string): estado is EstadoDaComanda {
  return (ESTADOS as readonly string[]).includes(estado);
}

/** The name of the account that did it; without the accounts list (no right to read it) the short id is all there is. */
export function nomeDoOperador(id: string | null, nomes: ReadonlyMap<string, string>): string {
  if (id === null) {
    return "—";
  }

  return nomes.get(id) ?? `Operador ${id.slice(0, 4)}`;
}

/** `?dia=AAAA-MM-DD` of the address; absent is the server's operating day of today. A date that does not exist is dropped. */
export function buscaDeRelatorios(bruto: Record<string, unknown>): { dia?: string } {
  const dia = bruto["dia"];
  if (typeof dia !== "string" || !/^2\d{3}-\d{2}-\d{2}$/.test(dia)) {
    return {};
  }

  const data = new Date(`${dia}T00:00:00Z`);
  return !Number.isNaN(data.getTime()) && data.toISOString().startsWith(dia) ? { dia } : {};
}

/** The share of `parte` in `total` as a whole percentage for a bar; never more than 100 nor less than 0. */
export function porcento(parte: number, total: number): number {
  if (total <= 0 || parte <= 0) {
    return 0;
  }

  return Math.min(100, Math.round((parte / total) * 100));
}

/** `2026-12-09` as `09/12/2026`. */
export function dataCurta(dia: string): string {
  return dia.split("-").reverse().join("/");
}

export const TAMANHO_DA_PAGINA = 20;

/** A day with nothing sold, nothing refunded and nobody who registered a payment: the screen draws one empty state, not a summary of zeros. */
export function diaSemMovimento(v: {
  totais: {
    pagamentos: number | string;
    estornos: number | string;
    comandasFechadas: number | string;
    comandasCanceladas: number | string;
  };
  porMetodo: readonly unknown[];
  porOperador: readonly unknown[];
}): boolean {
  const t = v.totais;
  return (
    Number(t.pagamentos) === 0 &&
    Number(t.estornos) === 0 &&
    Number(t.comandasFechadas) === 0 &&
    Number(t.comandasCanceladas) === 0 &&
    v.porMetodo.length === 0 &&
    v.porOperador.length === 0
  );
}

export const PERIODOS = [
  { value: "hoje", label: "Hoje" },
  { value: "7", label: "7 dias" },
  { value: "30", label: "30 dias" },
  { value: "mes", label: "Mês atual" },
] as const;
export type Periodo = (typeof PERIODOS)[number]["value"];

const doisDigitos = (n: number) => String(n).padStart(2, "0");
const diaLocal = (d: Date) => `${d.getFullYear()}-${doisDigitos(d.getMonth() + 1)}-${doisDigitos(d.getDate())}`;

/** The `de`/`ate` of a period ending today (this device's calendar). "Hoje" sends nothing: the server answers with its own operating day. */
export function intervaloDoPeriodo(periodo: Periodo, agora: Date): { de?: string; ate?: string } {
  if (periodo === "hoje") {
    return {};
  }

  const inicio = new Date(
    agora.getFullYear(),
    agora.getMonth(),
    periodo === "mes" ? 1 : agora.getDate() - (Number(periodo) - 1),
  );
  return { de: diaLocal(inicio), ate: diaLocal(agora) };
}

/** `de` and `ate` of the answer as words: one day or a range. */
export function periodoEmPalavras(de: string, ate: string): string {
  return de === ate ? dataCurta(de) : `${dataCurta(de)} a ${dataCurta(ate)}`;
}

/** The cash difference said in words, so it never rests on color or sign alone. */
export function veredictoDaDiferenca(centavos: number | string): {
  rotulo: string;
  tom: "success" | "warning" | "alert";
} {
  const valor = Number(centavos);
  if (valor === 0) {
    return { rotulo: "Confere", tom: "success" };
  }

  return valor < 0 ? { rotulo: "Falta", tom: "alert" } : { rotulo: "Sobra", tom: "warning" };
}

const SITUACOES_DO_TURNO: Readonly<Record<string, string>> = {
  concluida: "Concluído",
  pendente: "Aguardando aprovação",
  aprovada: "Aprovado",
};

export function rotuloDaSituacaoDoTurno(chave: string): string {
  return SITUACOES_DO_TURNO[chave] ?? chave;
}

/** Cost over revenue in basis points (3000) as "30,0%". */
export function cmvEmPorcento(pontosBase: number | string): string {
  return `${(Number(pontosBase) / 100).toFixed(1).replace(".", ",")}%`;
}

export function rotuloDoTipoDeCortesia(chave: string): string {
  return chave === "brinde" ? "Brinde" : "Cortesia";
}

/** `2,5 kg`; the base unit may be unknown. */
export function quantidadeComUnidade(quantidade: number | string, unidade: string | null): string {
  const texto = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 3 }).format(Number(quantidade));
  return unidade ? `${texto} ${unidade}` : texto;
}
