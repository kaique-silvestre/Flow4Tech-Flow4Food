/** The shift history as the Turnos tab reads it. The list carries only the cash difference (the methods come with one shift), so every number here is about cash. */
import type { Tone } from "@flow4tech/design-system";
import type { Turno } from "./logica";

export type FiltroDeTurnos = "todos" | "abertos" | "pendentes" | "diferenca" | "fechados";

export const FILTROS: readonly { id: FiltroDeTurnos; nome: string }[] = [
  { id: "todos", nome: "Todos" },
  { id: "abertos", nome: "Abertos" },
  { id: "pendentes", nome: "Aguardando aprovação" },
  { id: "diferenca", nome: "Com diferença" },
  { id: "fechados", nome: "Fechados" },
];

const PASSA: Record<FiltroDeTurnos, (t: Turno) => boolean> = {
  todos: () => true,
  abertos: (t) => t.fechadoEm === null,
  pendentes: (t) => t.fechadoEm !== null && t.situacao === "pendente",
  diferenca: (t) => t.fechadoEm !== null && (t.diferencaCentavos ?? 0) !== 0,
  fechados: (t) => t.fechadoEm !== null && t.situacao !== "pendente",
};

export function filtrarTurnos(turnos: readonly Turno[], filtro: FiltroDeTurnos): Turno[] {
  return turnos.filter(PASSA[filtro]);
}

export function resumoDosTurnos(turnos: readonly Turno[]) {
  const fechados = turnos.filter((t) => t.fechadoEm !== null);
  return {
    total: turnos.length,
    abertos: turnos.length - fechados.length,
    fechados: fechados.length,
    comDiferenca: filtrarTurnos(turnos, "diferenca").length,
    saldoCentavos: fechados.reduce((soma, t) => soma + (t.diferencaCentavos ?? 0), 0),
  };
}

export function situacaoDoTurno(t: Turno): { tom: Tone; texto: string } {
  if (t.fechadoEm === null) {
    return { tom: "success", texto: "Aberto" };
  }

  if (t.situacao === "pendente") {
    return { tom: "warning", texto: "Aguardando aprovação" };
  }

  return { tom: "neutral", texto: t.situacao === "aprovada" ? "Fechado, aprovado" : "Fechado" };
}
