export interface Comanda {
  id: string;
  numero: number;
  numeroTexto: string;
  identificacao: string;
  mesaId: string | null;
  abertaEm: string;
  versao: number;
  estado: string;
  garcomId: string;
  pessoas: number | null;
  observacao: string | null;
  /** When the bill was requested ("conta pedida"), or null. */
  contaPedidaEm: string | null;
  /** Filled by the list only (null on any other answer): the name of who holds the comanda. */
  garcomNome: string | null;
  /** Filled by the list only: what was launched, in cents. */
  consumoCentavos: number | null;
  /** Filled by the list only: the last launch, the opening when none. */
  ultimaAtividadeEm: string | null;
}

/** The status the server derives for a table: from its open comandas, or from a booking due soon ("reservada", only when free). */
export type StatusDaMesa = "livre" | "ocupada" | "aguardando-conta" | "reservada";

/** An unknown or missing value reads as free. */
export function statusDaMesa(valor: unknown): StatusDaMesa {
  return valor === "ocupada" || valor === "aguardando-conta" || valor === "reservada" ? valor : "livre";
}

export interface Mesa {
  id: string;
  identificacao: string;
  status: StatusDaMesa;
  /** Seats, when registered. */
  capacidade?: number | null;
}

export function paraComanda(c: Record<string, unknown>): Comanda {
  return {
    id: String(c["id"]),
    numero: Number(c["numero"]),
    numeroTexto: String(c["numeroTexto"]),
    identificacao: String(c["identificacao"]),
    mesaId: (c["mesaId"] as string | null | undefined) ?? null,
    abertaEm: String(c["abertaEm"] ?? ""),
    versao: Number(c["versao"] ?? 1),
    estado: String(c["estado"] ?? "aberta"),
    garcomId: String(c["garcomId"] ?? ""),
    pessoas: typeof c["pessoas"] === "number" ? c["pessoas"] : null,
    observacao: typeof c["observacao"] === "string" ? c["observacao"] : null,
    contaPedidaEm: typeof c["contaPedidaEm"] === "string" ? c["contaPedidaEm"] : null,
    garcomNome: typeof c["garcomNome"] === "string" ? c["garcomNome"] : null,
    consumoCentavos: c["consumoCentavos"] == null ? null : Number(c["consumoCentavos"]),
    ultimaAtividadeEm: typeof c["ultimaAtividadeEm"] === "string" ? c["ultimaAtividadeEm"] : null,
  };
}

export function paraMesa(m: Record<string, unknown>): Mesa {
  return {
    id: String(m["id"]),
    identificacao: String(m["identificacao"]),
    status: statusDaMesa(m["status"]),
    capacidade: m["capacidade"] == null ? null : Number(m["capacidade"]),
  };
}

/** "há 12 min", "há 1 h 05 min": elapsed time since the comanda opened, in the words the floor uses. */
export function tempoDecorrido(abertaEm: string, agora: number): string {
  const inicio = new Date(abertaEm).getTime();
  if (Number.isNaN(inicio)) {
    return "";
  }

  const minutos = Math.max(0, Math.floor((agora - inicio) / 60_000));
  if (minutos < 1) {
    return "agora";
  }

  if (minutos < 60) {
    return `há ${minutos} min`;
  }

  const h = Math.floor(minutos / 60);
  const m = minutos % 60;
  return `há ${h} h ${m.toString().padStart(2, "0")} min`;
}

/** The list search: a number ("12", "#12") or part of the name, ignoring case and accents. */
export function combinaBusca(comanda: Comanda, busca: string): boolean {
  const termo = normalizar(busca.trim().replace(/^#/, ""));
  if (termo === "") {
    return true;
  }

  return String(comanda.numero) === termo || normalizar(comanda.identificacao).includes(termo);
}

function normalizar(texto: string): string {
  return texto
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase();
}

/** The mesa an entered number refers to: its identification equals the digits (the seed and the owners name tables by number). */
export function acharMesaPorNumero(mesas: readonly Mesa[], digitos: string): Mesa | undefined {
  return mesas.find((m) => m.identificacao.trim().toLowerCase() === digitos);
}

/** What the floor calls a comanda: the table it holds ("Mesa 6") or the name it was given ("Ana e Beto", "Comanda 7"). */
export function nomeExibido(comanda: Pick<Comanda, "identificacao" | "mesaId">): string {
  return comanda.mesaId === null ? comanda.identificacao : `Mesa ${comanda.identificacao}`;
}
