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
