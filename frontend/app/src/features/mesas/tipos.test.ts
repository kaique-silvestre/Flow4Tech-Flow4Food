import { describe, expect, it } from "vitest";
import { infoDaMesa, tempoAberto } from "./mapa";
import { type MesaDoMapa, nomeDaMesa, paraMapa, resultadoDaTroca, semMesas, statusDaMesa, todasAsMesas } from "./tipos";

const mesa = (extra: Partial<MesaDoMapa> = {}): MesaDoMapa => ({
  id: "m1",
  identificacao: "1",
  capacidade: null,
  areaId: null,
  status: "livre",
  comandasAbertas: 0,
  abertaDesde: null,
  reservadaPara: null,
  ...extra,
});

describe("map parsing", () => {
  it("reads areas, tables and the derived fields", () => {
    const mapa = paraMapa({
      areas: [
        {
          id: "a1",
          nome: "Varanda",
          mesas: [
            {
              id: "m3",
              identificacao: "V1",
              capacidade: 4,
              areaId: "a1",
              status: "ocupada",
              comandasAbertas: 2,
              abertaDesde: "2026-11-11T20:00:00Z",
            },
          ],
        },
      ],
      semArea: [
        {
          id: "m9",
          identificacao: "Balcão",
          capacidade: null,
          areaId: null,
          status: "livre",
          comandasAbertas: 0,
          abertaDesde: null,
        },
      ],
    });

    expect(mapa.areas).toEqual([
      {
        id: "a1",
        nome: "Varanda",
        mesas: [
          mesa({
            id: "m3",
            identificacao: "V1",
            capacidade: 4,
            areaId: "a1",
            status: "ocupada",
            comandasAbertas: 2,
            abertaDesde: "2026-11-11T20:00:00Z",
          }),
        ],
      },
    ]);
    expect(mapa.semArea.map((m) => m.identificacao)).toEqual(["Balcão"]);
    expect(todasAsMesas(mapa).map((m) => m.id)).toEqual(["m3", "m9"]);
  });

  it("orders each group by the number of the table, not as text", () => {
    const grupo = (...nomes: string[]) => nomes.map((identificacao) => ({ id: identificacao, identificacao }));
    const mapa = paraMapa({
      areas: [{ id: "a1", nome: "Varanda", mesas: grupo("10", "11", "4", "V10", "V2", "5") }],
      semArea: grupo("12", "3", "Balcão"),
    });

    expect(mapa.areas[0]?.mesas.map((m) => m.identificacao)).toEqual(["4", "5", "10", "11", "V2", "V10"]);
    expect(todasAsMesas(mapa).map((m) => m.identificacao)).toEqual([
      "4",
      "5",
      "10",
      "11",
      "V2",
      "V10",
      "3",
      "12",
      "Balcão",
    ]);
  });

  it("treats a missing or unknown status as free and a missing list as empty", () => {
    expect(statusDaMesa("qualquer")).toBe("livre");
    expect(statusDaMesa(undefined)).toBe("livre");
    expect(statusDaMesa("aguardando-conta")).toBe("aguardando-conta");
    expect(paraMapa({})).toEqual({ areas: [], semArea: [] });
  });

  it("keeps a reserved table reserved, with the booked time, never free", () => {
    expect(statusDaMesa("reservada")).toBe("reservada");
    const [reservada] = paraMapa({
      semArea: [{ id: "m1", identificacao: "1", status: "reservada", reservadaPara: "2026-11-11T22:00:00Z" }],
    }).semArea;
    expect(reservada).toMatchObject({ status: "reservada", reservadaPara: "2026-11-11T22:00:00Z" });
  });

  it("says there is nothing to show for an empty map, even with empty areas", () => {
    expect(semMesas(paraMapa({}))).toBe(true);
    expect(semMesas(paraMapa({ areas: [{ id: "a", nome: "Vazia", mesas: [] }] }))).toBe(true);
    expect(semMesas(paraMapa({ semArea: [{ id: "m", identificacao: "1" }] }))).toBe(false);
  });
});

describe("table card text", () => {
  const agora = Date.parse("2026-11-11T20:12:00Z");
  const linha = (extra: Partial<MesaDoMapa>, celular = false) => infoDaMesa(mesa(extra), [], agora, celular);

  it("writes nothing under a free table", () => {
    expect(linha({ capacidade: 4 })).toBe("");
  });

  it("shows the time since the first comanda opened, and the count only when there is more than one", () => {
    const aberta = { status: "ocupada" as const, abertaDesde: "2026-11-11T20:00:00Z" };
    expect(linha({ ...aberta, comandasAbertas: 1 })).toBe("12 min");
    expect(linha({ ...aberta, comandasAbertas: 3 })).toBe("3 comandas · 12 min");
    expect(linha({ status: "ocupada", comandasAbertas: 2 })).toBe("2 comandas");
  });

  it("writes the hours in the short words of the comandas screens, longer on the phone", () => {
    expect(tempoAberto("2026-11-11T17:41:00Z", agora, false)).toBe("2h31");
    expect(tempoAberto("2026-11-11T17:41:00Z", agora, true)).toBe("2h 31min");
    expect(tempoAberto("2026-11-11T20:11:30Z", agora, false)).toBe("agora");
    expect(tempoAberto("ontem", agora, false)).toBe("");
  });

  it("writes the booked time of a reserved table on the device clock, with the guest when known", () => {
    const reservada = { status: "reservada" as const, reservadaPara: new Date(2026, 10, 11, 20, 30).toISOString() };
    expect(linha(reservada)).toBe("20:30");
    expect(infoDaMesa(mesa(reservada), [], agora, false, "Família Prado")).toBe("20:30 · Família Prado");
    expect(linha({ status: "reservada" })).toBe("");
  });

  it("calls a bare number Mesa N and keeps a house name as it is", () => {
    expect(nomeDaMesa({ identificacao: "12" })).toBe("Mesa 12");
    expect(nomeDaMesa({ identificacao: " 5 " })).toBe("Mesa 5");
    expect(nomeDaMesa({ identificacao: "Varanda 3" })).toBe("Varanda 3");
  });
});

describe("move answers", () => {
  it.each([
    [200, undefined, true, false],
    [403, undefined, false, false],
    [404, "nao-encontrada", false, true],
    [409, "versao-desatualizada", false, true],
    [409, "comanda-nao-aberta", false, true],
    [409, "mesma-mesa", false, false],
    [409, "mesas-desligadas", false, true],
    [500, undefined, false, false],
  ])("status %s %s: ok=%s, reload=%s", (status, codigo, ok, recarregar) => {
    const r = resultadoDaTroca(status, codigo);

    expect(r.ok).toBe(ok);
    if (!r.ok) {
      expect(r.recarregar).toBe(recarregar);
      expect(r.mensagem.length).toBeGreaterThan(10);
    }
  });

  it("tells a stale version apart and keeps the person's choice by asking to tap Mover again", () => {
    const r = resultadoDaTroca(409, "versao-desatualizada");

    expect(r.ok).toBe(false);
    expect(!r.ok && r.mensagem).toContain("outro aparelho");
    expect(!r.ok && r.mensagem).toContain("Mover");
  });
});
