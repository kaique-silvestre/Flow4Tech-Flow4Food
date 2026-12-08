import { describe, expect, it } from "vitest";
import type { Comanda } from "../comandas/tipos";
import { MAXIMO_DE_COMANDAS, procurar, trechos } from "./regras";

const telas = [
  { to: "/salao", label: "Comandas", grupo: "Operação" },
  { to: "/salao/cardapio", label: "Cardápio", grupo: "Operação" },
  { to: "/salao/caixa", label: "Caixa", grupo: "Gestão" },
];
const comanda = (numero: number, identificacao: string, extra: Partial<Comanda> = {}): Comanda => ({
  id: `c${numero}`,
  numero,
  numeroTexto: `#${numero}`,
  identificacao,
  mesaId: null,
  abertaEm: "2026-12-08T12:00:00Z",
  versao: 1,
  estado: "aberta",
  garcomId: "g1",
  pessoas: null,
  observacao: null,
  contaPedidaEm: null,
  garcomNome: "Rafael",
  consumoCentavos: 0,
  ultimaAtividadeEm: null,
  ...extra,
});
const comandas = [comanda(7, "Ana"), comanda(12, "4", { mesaId: "m4", garcomNome: "Marina" })];
const nomes = (texto: string) => {
  const achado = procurar(texto, telas, comandas);
  return [achado.telas.map((t) => t.label), achado.comandas.map((c) => c.numero)];
};

describe("global search", () => {
  it("lists the screens, and no comanda, before anything is typed", () => {
    expect(nomes("  ")).toEqual([["Comandas", "Cardápio", "Caixa"], []]);
  });

  it("finds screens ignoring case and accents, and by the name of their group", () => {
    expect(nomes("CARDAPIO")).toEqual([["Cardápio"], []]);
    expect(nomes("gestao")).toEqual([["Caixa"], []]);
  });

  it("finds an open comanda by number, name, table and waiter; every word has to match", () => {
    expect(nomes("#7")[1]).toEqual([7]);
    expect(nomes("ana")[1]).toEqual([7]);
    expect(nomes("mesa 4")[1]).toEqual([12]);
    expect(nomes("marina")[1]).toEqual([12]);
    expect(nomes("ana marina")).toEqual([[], []]);
  });

  it("puts the comanda of the typed number first and keeps the total when it cuts", () => {
    const muitas = Array.from({ length: 9 }, (_, i) => comanda(20 + i, `Extra ${i}`)).concat(comanda(2, "Bia"));
    const achado = procurar("2", [], muitas);
    expect(achado.comandas[0]?.numero).toBe(2);
    expect(achado.comandas).toHaveLength(MAXIMO_DE_COMANDAS);
    expect(achado.totalDeComandas).toBe(10);
  });

  it("splits a text in what matched and what did not, keeping the accents", () => {
    expect(trechos("Cardápio", "dap")).toEqual([
      { texto: "Car", achado: false },
      { texto: "dáp", achado: true },
      { texto: "io", achado: false },
    ]);
    expect(trechos("Caixa", "")).toEqual([{ texto: "Caixa", achado: false }]);
  });
});
