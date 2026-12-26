import type { Selo } from "../../cozinha/resumo";
import { minutosAberta } from "../lista";
import { type Comanda, combinaBusca, nomeExibido } from "../tipos";
import type { ItensPorComanda } from "./itens";

const relogio = new Intl.DateTimeFormat("pt-BR", { hour: "2-digit", minute: "2-digit" });

/** "21:14"; empty for an instant that is not one. */
export function hora(quando: string): string {
  const data = new Date(quando);
  return Number.isNaN(data.getTime()) ? "" : relogio.format(data);
}

/* The rules of the comandas screen of the tablet and the computer (prototype #m=web): here the alert is the age of the comanda, and the filters and orders are the web's. Kept apart from
   lista.ts so the phone does not download them. */

/** An open comanda this old is "em alerta" on the web (the prototype's `STALE_MIN`); like the 40 minutes of the phone, a display rule and never a bill rule. */
export const ALERTA_APOS_MINUTOS = 90;

export function emAlerta(comanda: Comanda, agora: number): boolean {
  return comanda.contaPedidaEm === null && minutosAberta(comanda, agora) >= ALERTA_APOS_MINUTOS;
}

/** "57 min", "1h37": the web's shorter words for a span of minutes. */
export function duracaoNaWeb(minutos: number): string {
  return minutos < 60 ? `${minutos} min` : `${Math.floor(minutos / 60)}h${(minutos % 60).toString().padStart(2, "0")}`;
}

export interface Resumo {
  /** Without a requested bill. */
  abertas: number;
  emAlerta: number;
  ativas: number;
  /** Null when the server did not say what some comanda consumed: no money is shown then. */
  consumoCentavos: number | null;
  aguardando: number;
  aReceberCentavos: number | null;
  tempoMedioMinutos: number;
}

function somar(comandas: readonly Comanda[]): number | null {
  return comandas.reduce<number | null>(
    (total, c) => (total === null || c.consumoCentavos === null ? null : total + c.consumoCentavos),
    0,
  );
}

export function resumir(comandas: readonly Comanda[], agora: number): Resumo {
  const aguardando = comandas.filter((c) => c.contaPedidaEm !== null);
  const minutos = comandas.reduce((total, c) => total + minutosAberta(c, agora), 0);
  const consumoCentavos = somar(comandas);
  return {
    abertas: comandas.length - aguardando.length,
    emAlerta: comandas.filter((c) => emAlerta(c, agora)).length,
    ativas: comandas.length,
    consumoCentavos,
    aguardando: aguardando.length,
    aReceberCentavos: consumoCentavos === null ? null : somar(aguardando),
    tempoMedioMinutos: comandas.length === 0 ? 0 : Math.round(minutos / comandas.length),
  };
}

export type FiltroNaWeb = "todas" | "abertas" | "aguardando" | "alerta";

export function filtrarNaWeb(
  comandas: readonly Comanda[],
  filtro: FiltroNaWeb,
  busca: string,
  agora: number,
): Comanda[] {
  const passa: Record<FiltroNaWeb, (c: Comanda) => boolean> = {
    todas: () => true,
    abertas: (c) => c.contaPedidaEm === null,
    aguardando: (c) => c.contaPedidaEm !== null,
    alerta: (c) => emAlerta(c, agora),
  };
  return comandas.filter((c) => passa[filtro](c) && combinaBusca(c, busca));
}

export const ORDENS = ["recentes", "antigas", "valor", "tempo", "cozinha"] as const;
export type Ordem = (typeof ORDENS)[number];

export const COLUNAS = ["numero", "status", "comanda", "garcom", "abertura", "tempo", "itens", "total"] as const;
export type Coluna = (typeof COLUNAS)[number];

export interface OrdemDaTabela {
  key: Coluna;
  direction: "ascending" | "descending";
}

export const ORDEM_INICIAL_DA_TABELA: OrdemDaTabela = { key: "tempo", direction: "descending" };

/** Pressing the sorted column turns it around; pressing another one starts ascending. */
export function ordenarPor(atual: OrdemDaTabela, key: Coluna): OrdemDaTabela {
  return { key, direction: atual.key === key && atual.direction === "ascending" ? "descending" : "ascending" };
}

const instante = (quando: string) => new Date(quando).getTime() || 0;
const porTexto = (a: string, b: string) => a.localeCompare(b, "pt-BR", { numeric: true });

/** The pinned ones come first in every order. */
function comFixadasNoTopo(
  comandas: readonly Comanda[],
  fixadas: ReadonlySet<string>,
  comparar: (a: Comanda, b: Comanda) => number,
): Comanda[] {
  return [...comandas].sort((a, b) => Number(fixadas.has(b.id)) - Number(fixadas.has(a.id)) || comparar(a, b));
}

/** "Cozinha primeiro": what is ready to be taken to the table, then what is being prepared, then what was delivered ("recusado" is only the badge of an item). */
const VEZ_DO_SELO: Readonly<Record<Selo, number>> = { pronto: 0, "em-preparo": 1, recusado: 2, entregue: 3 };

export function ordenarCartoes(
  comandas: readonly Comanda[],
  ordem: Ordem,
  fixadas: ReadonlySet<string>,
  selos: ReadonlyMap<string, Selo> = new Map(),
): Comanda[] {
  const vez = (c: Comanda) => {
    const selo = selos.get(c.id);
    return selo ? VEZ_DO_SELO[selo] : 4;
  };
  const maisAntiga = (a: Comanda, b: Comanda) => instante(a.abertaEm) - instante(b.abertaEm);
  const maisRecente = (a: Comanda, b: Comanda) =>
    instante(b.ultimaAtividadeEm ?? b.abertaEm) - instante(a.ultimaAtividadeEm ?? a.abertaEm);
  const por: Record<Ordem, (a: Comanda, b: Comanda) => number> = {
    recentes: maisRecente,
    antigas: maisAntiga,
    valor: (a, b) => (b.consumoCentavos ?? -1) - (a.consumoCentavos ?? -1),
    tempo: maisAntiga,
    cozinha: (a, b) => vez(a) - vez(b) || maisRecente(a, b),
  };
  return comFixadasNoTopo(comandas, fixadas, por[ordem]);
}

export function ordenarTabela(
  comandas: readonly Comanda[],
  ordem: OrdemDaTabela,
  fixadas: ReadonlySet<string>,
  itens: ItensPorComanda = new Map(),
): Comanda[] {
  const por: Record<Coluna, (a: Comanda, b: Comanda) => number> = {
    numero: (a, b) => a.numero - b.numero,
    status: (a, b) => Number(a.contaPedidaEm !== null) - Number(b.contaPedidaEm !== null),
    comanda: (a, b) => porTexto(nomeExibido(a), nomeExibido(b)),
    garcom: (a, b) => porTexto(a.garcomNome ?? "", b.garcomNome ?? ""),
    abertura: (a, b) => instante(a.abertaEm) - instante(b.abertaEm),
    // The longer it has been open, the earlier it was opened.
    tempo: (a, b) => instante(b.abertaEm) - instante(a.abertaEm),
    itens: (a, b) => (itens.get(a.id)?.quantidade ?? -1) - (itens.get(b.id)?.quantidade ?? -1),
    total: (a, b) => (a.consumoCentavos ?? -1) - (b.consumoCentavos ?? -1),
  };
  const sentido = ordem.direction === "ascending" ? 1 : -1;
  return comFixadasNoTopo(comandas, fixadas, (a, b) => sentido * por[ordem.key](a, b));
}
