import { describe, expect, it } from "vitest";
import { desde, tempoDoTurno } from "./tempo";

describe("how long the shift is open", () => {
  const agora = new Date(2026, 10, 30, 22, 0).getTime();
  const ha = (minutos: number) => new Date(agora - minutos * 60_000).toISOString();

  it.each([
    [-3, "0 min"],
    [59, "59 min"],
    [120, "2 h"],
    [318, "5 h 18 min"],
    [1_625, "27 h 05 min"],
  ])("says %i minutes as %s", (minutos, palavra) => {
    expect(tempoDoTurno(ha(minutos), agora)).toBe(palavra);
  });

  it("names the day of a shift opened before today", () => {
    expect(desde(ha(60), agora)).toBe("21:00");
    expect(desde(ha(26 * 60), agora)).toMatch(/^29\/11.*20:00$/);
  });
});
