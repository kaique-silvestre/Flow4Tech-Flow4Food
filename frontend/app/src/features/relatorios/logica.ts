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

/** Basis points (3000) as "30,0%". */
export function pontosEmPorcento(pontosBase: number | string): string {
  return `${(Number(pontosBase) / 100).toFixed(1).replace(".", ",")}%`;
}

/** Cost over revenue in basis points (3000) as "30,0%". */
export function cmvEmPorcento(pontosBase: number | string): string {
  return pontosEmPorcento(pontosBase);
}

export function rotuloDoTipoDeCortesia(chave: string): string {
  return chave === "brinde" ? "Brinde" : "Cortesia";
}

/** `2,5 kg`; the base unit may be unknown. */
export function quantidadeComUnidade(quantidade: number | string, unidade: string | null): string {
  const texto = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 3 }).format(Number(quantidade));
  return unidade ? `${texto} ${unidade}` : texto;
}

/** The payment methods the filters offer, in the order of the screen. */
export const METODOS = Object.keys(ROTULOS_DE_METODO);

type OrdemDosProdutos = "quantidade" | "receita";
export const ORDENS_DOS_PRODUTOS = [
  { value: "quantidade", label: "Quantidade" },
  { value: "receita", label: "Receita" },
] as const;

/** The filters shared by the sales reports of waiter, product and peak. Empty text is "all". */
export interface FiltrosDeVendas {
  garcomId: string;
  metodo: string;
  categoriaId: string;
  ordem: OrdemDosProdutos;
}

export const SEM_FILTROS: FiltrosDeVendas = { garcomId: "", metodo: "", categoriaId: "", ordem: "quantidade" };

/** How many of the three narrowing filters are on (the order of the ranking is not a filter). */
export function filtrosLigados(f: FiltrosDeVendas): number {
  return [f.garcomId, f.metodo, f.categoriaId].filter((v) => v !== "").length;
}

/** The query every sales report takes: the period and the filters that are on. */
export function consultaDeVendas(i: { de?: string | undefined; ate?: string | undefined }, f: FiltrosDeVendas) {
  return {
    ...(i.de ? { de: i.de } : {}),
    ...(i.ate ? { ate: i.ate } : {}),
    ...(f.garcomId ? { garcomId: f.garcomId } : {}),
    ...(f.metodo ? { metodo: f.metodo } : {}),
    ...(f.categoriaId ? { categoriaId: f.categoriaId } : {}),
  };
}

/** Change from `anterior` to `atual` in basis points; nothing to compare against is `null`. */
export function variacaoEmPontos(atual: number, anterior: number): number | null {
  return anterior > 0 ? Math.round(((atual - anterior) / anterior) * 10_000) : null;
}

/**
 * A change in basis points said in words, so it never rests on color or sign alone. Each caller gives its own wording of the three cases:
 * what follows "Sem vendas" when there is nothing to compare, what follows "Igual" when it did not move, and what follows "a mais/a menos que".
 */
export function mudancaEmPalavras(
  pontosBase: number | string | null | undefined,
  frases: { semBase: string; igual: string; que: string },
): string {
  if (pontosBase === null || pontosBase === undefined) {
    return `Sem vendas ${frases.semBase} para comparar.`;
  }

  const pontos = Number(pontosBase);
  if (pontos === 0) {
    return `Igual ${frases.igual}.`;
  }

  return `${pontosEmPorcento(Math.abs(pontos))} a ${pontos > 0 ? "mais" : "menos"} que ${frases.que}.`;
}

/** The change against the previous period said in words ("12,5% a mais que 02/12 a 08/12"). */
export function variacaoEmPalavras(
  pontosBase: number | string | null | undefined,
  anterior: { de: string; ate: string },
): string {
  const quando = periodoEmPalavras(anterior.de, anterior.ate);
  return mudancaEmPalavras(pontosBase, { semBase: `em ${quando}`, igual: `a ${quando}`, que: quando });
}

export function pluralizar(n: number, singular: string, plural: string): string {
  return `${n} ${n === 1 ? singular : plural}`;
}

export const DIAS_DA_SEMANA = [
  "Domingo",
  "Segunda-feira",
  "Terça-feira",
  "Quarta-feira",
  "Quinta-feira",
  "Sexta-feira",
  "Sábado",
] as const;

/** `19` as "19h". */
export function horaEmPalavras(hora: number | string): string {
  return `${Number(hora)}h`;
}
