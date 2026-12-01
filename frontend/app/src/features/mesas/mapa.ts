import { formatBRL } from "@flow4tech/design-system";
import { duracao, estadoDaComanda } from "../comandas/lista";
import type { Comanda, StatusDaMesa } from "../comandas/tipos";
import { duracaoNaWeb } from "../comandas/web/regras";
import type { MesaDoMapa } from "./tipos";

/** The state of a table as it is said aloud, in the name of its card. */
export const ESTADO_FALADO: Record<StatusDaMesa, string> = {
  livre: "livre",
  ocupada: "ocupada",
  "aguardando-conta": "aguardando conta",
  reservada: "reservada",
};

export type FiltroDoMapa = StatusDaMesa | "";

/** The chips of the map, in order; the phone has the short words of the prototype. */
export const FILTROS: readonly { valor: FiltroDoMapa; rotulo: string; curto?: string }[] = [
  { valor: "", rotulo: "Todas" },
  { valor: "livre", rotulo: "Livres" },
  { valor: "ocupada", rotulo: "Ocupadas" },
  { valor: "aguardando-conta", rotulo: "Aguardando conta", curto: "Conta" },
  { valor: "reservada", rotulo: "Reservadas", curto: "Reservas" },
];

export const emUso = (mesa: MesaDoMapa) => mesa.status === "ocupada" || mesa.status === "aguardando-conta";

const horaLocal = new Intl.DateTimeFormat("pt-BR", { hour: "2-digit", minute: "2-digit" });

/** The four indicators of the map, counted over every table the server sent. */
export function resumoDoSalao(mesas: readonly MesaDoMapa[]) {
  const de = (status: StatusDaMesa) => mesas.filter((m) => m.status === status);
  const aguardando = de("aguardando-conta").length;
  const reservadas = de("reservada");
  const horarios = reservadas
    .flatMap((m) => (m.reservadaPara ? [Date.parse(m.reservadaPara)] : []))
    .sort((a, b) => a - b)
    .map((instante) => horaLocal.format(instante));
  return [
    {
      rotulo: "Livres",
      valor: de("livre").length,
      nota: `de ${mesas.length} ${mesas.length === 1 ? "mesa" : "mesas"}`,
    },
    {
      rotulo: "Ocupadas",
      valor: de("ocupada").length,
      nota: `${mesas.length === 0 ? 0 : Math.round((mesas.filter(emUso).length / mesas.length) * 100)}% do salão em uso`,
    },
    { rotulo: "Aguardando conta", valor: aguardando, nota: aguardando > 0 ? "Prontas para liberar" : "Nenhuma" },
    { rotulo: "Reservadas", valor: reservadas.length, nota: horarios.join(", ") || "Nenhuma" },
  ];
}

export const lugaresDaMesa = ({ capacidade }: MesaDoMapa) =>
  capacidade === null ? "" : `${capacidade} ${capacidade === 1 ? "lugar" : "lugares"}`;

/** What was launched on the table, only when the caller sees every one of its comandas (a part of the money would read as the whole). */
export function consumoDaMesa(mesa: MesaDoMapa, comandas: readonly Comanda[]): number | null {
  const daMesa = comandas.filter((c) => c.mesaId === mesa.id);
  if (daMesa.length === 0 || daMesa.length < mesa.comandasAbertas || daMesa.some((c) => c.consumoCentavos === null)) {
    return null;
  }

  return daMesa.reduce((soma, c) => soma + (c.consumoCentavos ?? 0), 0);
}

/** A comanda of the table is idle too long: the same rule that writes "Parada" in the list. */
export function mesaParada(mesa: MesaDoMapa, comandas: readonly Comanda[], agora: number): boolean {
  return comandas.some((c) => c.mesaId === mesa.id && estadoDaComanda(c, agora).status === "parada");
}

/** The booked time of a reserved table on the device clock; empty when the server gave none. */
export const horaDaReserva = ({ reservadaPara }: MesaDoMapa) =>
  reservadaPara ? horaLocal.format(new Date(reservadaPara)) : "";

/** How long a table or a comanda has been open, in the words of the comandas screens: "agora", "2h 31min" on the phone, "2h31" above it. */
export function tempoAberto(desde: string, agora: number, celular: boolean): string {
  const minutos = Math.floor((agora - Date.parse(desde)) / 60_000);
  if (Number.isNaN(minutos)) {
    return "";
  }

  if (minutos < 1) {
    return "agora";
  }

  return celular ? duracao(minutos) : duracaoNaWeb(minutos);
}

/**
 * The line under the state: the booked time and the guest of a reserved table; how many comandas (when more than one), the time since the first one opened and the value of a table in use. A free
 * table has none.
 */
export function infoDaMesa(
  mesa: MesaDoMapa,
  comandas: readonly Comanda[],
  agora: number,
  celular: boolean,
  hospede?: string,
): string {
  if (mesa.status === "livre") {
    return "";
  }

  const consumo = consumoDaMesa(mesa, comandas);
  const partes =
    mesa.status === "reservada"
      ? [horaDaReserva(mesa), hospede ?? ""]
      : [
          mesa.comandasAbertas > 1 ? `${mesa.comandasAbertas} comandas` : "",
          mesa.abertaDesde === null ? "" : tempoAberto(mesa.abertaDesde, agora, celular),
          consumo === null ? "" : formatBRL(consumo),
        ];
  return partes.filter((parte) => parte !== "").join(" · ");
}
