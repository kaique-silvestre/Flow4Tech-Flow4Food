import { formatBRL } from "@flow4tech/design-system";
import type { Plano } from "./api";

export const precoEmTexto = (centavos: number | null) =>
  centavos === null ? "Sem preço" : `${formatBRL(centavos)}/mês`;

export const limiteEmTexto = (limite: number | null) => (limite === null ? "Sem limite" : String(limite));

/** The plan in one line for a choice: name, price and limits. */
export const resumoDoPlano = (p: Plano) =>
  `${p.nome} · ${precoEmTexto(p.precoMensalEmCentavos)} · usuários: ${limiteEmTexto(p.limiteUsuarios).toLowerCase()} · unidades: ${limiteEmTexto(p.limiteUnidades).toLowerCase()}`;

/** The number typed in a limit field: blank = no limit, a whole number from 1; anything else is not valid (undefined). */
export function limiteDoCampo(texto: string): number | null | undefined {
  if (texto.trim() === "") {
    return null;
  }

  const n = Number(texto);
  return Number.isInteger(n) && n >= 1 ? n : undefined;
}
