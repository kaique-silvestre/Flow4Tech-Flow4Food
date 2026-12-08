import { describe, expect, it } from "vitest";
import type { Turno } from "./logica";
import { filtrarTurnos, resumoDosTurnos, situacaoDoTurno } from "./regrasDosTurnos";

const turno = (id: string, extra: Partial<Turno> = {}): Turno => ({
  id,
  operadorId: "o1",
  abertoEm: "2026-11-06T14:30:00Z",
  fechadoEm: "2026-11-06T22:00:00Z",
  fundoCentavos: 10_000,
  recebidoDinheiroCentavos: 0,
  contadoCentavos: 10_000,
  esperadoCentavos: 10_000,
  esperadoOculto: false,
  diferencaCentavos: 0,
  diferencaTexto: "Confere",
  situacao: "concluida",
  suprimentosCentavos: 0,
  sangriasCentavos: 0,
  contagens: [],
  ...extra,
});

const aberto = turno("a", { fechadoEm: null, diferencaCentavos: null, contadoCentavos: null });
const pendente = turno("p", { situacao: "pendente", diferencaCentavos: -3_000 });
const aprovado = turno("v", { situacao: "aprovada", diferencaCentavos: 500 });
const conferido = turno("c");
const todos = [aberto, pendente, aprovado, conferido];

describe("shifts of the history", () => {
  it("an open shift is not read as closed just because the server sends no situation", () => {
    expect(situacaoDoTurno(aberto).texto).toBe("Aberto");
    expect(situacaoDoTurno(pendente).texto).toBe("Aguardando aprovação");
    expect(situacaoDoTurno(aprovado).texto).toBe("Fechado, aprovado");
    expect(situacaoDoTurno(conferido).texto).toBe("Fechado");
  });

  it.each([
    ["todos", ["a", "p", "v", "c"]],
    ["abertos", ["a"]],
    ["pendentes", ["p"]],
    ["diferenca", ["p", "v"]],
    ["fechados", ["v", "c"]],
  ] as const)("filters %s", (filtro, ids) => {
    expect(filtrarTurnos(todos, filtro).map((t) => t.id)).toEqual(ids);
  });

  it("sums the cash differences with their sign, only of closed shifts", () => {
    expect(resumoDosTurnos(todos)).toEqual({
      total: 4,
      abertos: 1,
      fechados: 3,
      comDiferenca: 2,
      saldoCentavos: -2_500,
    });
  });
});
