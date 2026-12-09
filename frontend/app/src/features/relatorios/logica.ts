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
