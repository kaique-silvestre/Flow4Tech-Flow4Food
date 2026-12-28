import type { components } from "@flow4tech/api-client";
import { formatBRL } from "@flow4tech/design-system";

export type Compra = components["schemas"]["CompraDto"];

export const data = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });
export const reais = (centavos: number | string | null) => (centavos === null ? null : formatBRL(Number(centavos)));
/** A date without time (yyyy-mm-dd) as dd/mm/yyyy, untouched by the time zone. */
export const dia = (iso: string) => iso.split("-").reverse().join("/");

export const SITUACOES: Record<string, string> = {
  aguardando: "Aguardando entrega",
  parcial: "Recebida em parte",
  recebida: "Recebida",
  cancelada: "Cancelada",
  estornada: "Estornada",
};

export const TIPOS: Record<string, string> = { vista: "à vista", prazo: "a prazo", agendada: "agendada" };

type ProximoPedido = NonNullable<components["schemas"]["FornecedorDto"]["proximoPedido"]>;

const NOMES_DOS_DIAS = ["domingo", "segunda", "terça", "quarta", "quinta", "sexta", "sábado"];
/** The weekday of a date without time (yyyy-mm-dd), untouched by the time zone. */
const diaDaSemana = (iso: string) => NOMES_DOS_DIAS[new Date(`${iso}T00:00:00Z`).getUTCDay()] as string;
/** "16:00" as "16h", "16:30" as "16h30". */
const hora = (hhmm: string) => `${Number(hhmm.slice(0, 2))}h${hhmm.slice(3) === "00" ? "" : hhmm.slice(3)}`;

/** Until when to order, as it is said: "Pedir até amanhã, 16h". The days come counted by the server, on the calendar of the unit. */
export function pedirAte(p: ProximoPedido): string {
  const dias = Number(p.emDias);
  const quando =
    dias === 0
      ? "hoje"
      : dias === 1
        ? "amanhã"
        : dias < 7
          ? diaDaSemana(p.pedirAte)
          : `${diaDaSemana(p.pedirAte)}, ${dia(p.pedirAte).slice(0, 5)}`;
  return `Pedir até ${quando}${p.horarioLimite ? `, ${hora(p.horarioLimite)}` : ""}`;
}

export const chegaEm = (p: ProximoPedido) => `${diaDaSemana(p.entregaEm)}, ${dia(p.entregaEm).slice(0, 5)}`;
