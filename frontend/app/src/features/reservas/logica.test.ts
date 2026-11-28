import { describe, expect, it } from "vitest";
import { buscaDeReservas } from "./dia";
import {
  agrupar,
  chegadaAntecipada,
  FORMULARIO_VAZIO,
  type Formulario,
  mensagemDaReserva,
  quando,
  type Reserva,
  resumoDaEspera,
  validarReserva,
} from "./logica";

/** Local wall-clock instants, so the expected hours do not depend on the machine's time zone. */
const em = (dia: number, hora: number, minuto = 0) => new Date(2026, 10, dia, hora, minuto).toISOString();
const reserva = (extra: Partial<Reserva> = {}): Reserva => ({
  id: "r1",
  mesaId: null,
  nome: "Ana",
  telefone: null,
  pessoas: 4,
  horario: em(28, 20),
  diaOperacional: "2026-11-28",
  observacao: null,
  estado: "reservada",
  comandaId: null,
  ...extra,
});

describe("day in the address", () => {
  it("keeps a real date", () => {
    expect(buscaDeReservas({ dia: "2026-11-30" })).toEqual({ dia: "2026-11-30" });
  });

  it.each([undefined, 12, "", "amanhã", "2026-02-30", "0002-11-28", "2026-11-28T10:00"])("drops %s", (valor) => {
    expect(buscaDeReservas({ dia: valor })).toEqual({});
  });
});

describe("list of the day", () => {
  it("separates who is still waited for from the closed ones, each by time", () => {
    const grupos = agrupar([
      reserva({ id: "b", horario: em(28, 21) }),
      reserva({ id: "c", estado: "chegou", horario: em(28, 19) }),
      reserva({ id: "a", horario: em(28, 20) }),
      reserva({ id: "d", estado: "cancelada", horario: em(28, 18) }),
    ]);

    expect(grupos.aguardando.map((r) => r.id)).toEqual(["a", "b"]);
    expect(grupos.encerradas.map((r) => r.id)).toEqual(["d", "c"]);
  });

  it("sums who is still waited for", () => {
    expect(resumoDaEspera([reserva({ pessoas: 4 }), reserva({ pessoas: 3 })])).toBe("2 reservas · 7 pessoas");
    expect(resumoDaEspera([reserva({ pessoas: 1 })])).toBe("1 reserva · 1 pessoa");
  });

  it("writes the hour, and the date too when it falls after midnight of the operating day", () => {
    expect(quando(reserva({ horario: em(28, 20, 5) }))).toEqual({ hora: "20:05", data: null });
    expect(quando(reserva({ horario: em(29, 0, 30) }))).toEqual({ hora: "00:30", data: "29/11" });
  });

  it("asks before an arrival more than two hours early", () => {
    const agora = new Date(2026, 10, 28, 18, 0).getTime();
    expect(chegadaAntecipada(reserva({ horario: em(28, 20) }), agora)).toBe(false);
    expect(chegadaAntecipada(reserva({ horario: em(28, 20, 1) }), agora)).toBe(true);
    expect(chegadaAntecipada(reserva({ horario: em(28, 12) }), agora)).toBe(false);
  });
});

describe("new reservation form", () => {
  const agora = new Date(2026, 10, 28, 12, 0).getTime();
  const preenchido: Formulario = {
    nome: "  Ana   Souza ",
    telefone: "(31) 99645-1180",
    pessoas: "4",
    dia: "2026-11-28",
    hora: "20:00",
    mesaId: "m1",
    observacao: " Aniversário ",
  };

  it("builds the body with the instant of the device's wall clock", () => {
    expect(validarReserva(preenchido, agora)).toEqual({
      erros: {},
      corpo: {
        nome: "Ana Souza",
        telefone: "(31) 99645-1180",
        pessoas: 4,
        horario: em(28, 20),
        mesaId: "m1",
        observacao: "Aniversário",
      },
    });
  });

  it("sends null for what was left blank", () => {
    const { corpo } = validarReserva({ ...preenchido, telefone: " ", mesaId: "", observacao: "" }, agora);
    expect(corpo).toMatchObject({ telefone: null, mesaId: null, observacao: null });
  });

  it("asks for the required fields and builds no body", () => {
    expect(validarReserva(FORMULARIO_VAZIO, agora)).toEqual({
      erros: {
        nome: "Informe o nome.",
        pessoas: "Informe quantas pessoas, de 1 a 999.",
        dia: "Escolha a data.",
        hora: "Escolha o horário.",
      },
      corpo: null,
    });
  });

  it.each(["0", "1000", "2,5", "-1", "quatro"])("refuses %s people", (pessoas) => {
    expect(validarReserva({ ...preenchido, pessoas }, agora).erros.pessoas).toBeDefined();
  });

  it.each(["1234567", "1234567890123456", "31 9964a-1180", "31+996451180"])("refuses the phone %s", (telefone) => {
    expect(validarReserva({ ...preenchido, telefone }, agora).erros.telefone).toBeDefined();
  });

  it("refuses a time that has passed", () => {
    expect(validarReserva({ ...preenchido, hora: "11:59" }, agora).erros.hora).toBe(
      "Escolha um horário que ainda não passou.",
    );
  });
});

describe("words of each refusal", () => {
  const texto = (acao: Parameters<typeof mensagemDaReserva>[0], status: number, codigo?: string) =>
    mensagemDaReserva(acao, status, codigo, { mesa: "Mesa 6", hora: "20:00" });

  it("names the table and the time of a conflict", () => {
    expect(texto("criar", 409, "sobreposta")).toEqual({
      texto: "Mesa 6 já tem reserva a menos de 2 horas das 20:00. Escolha outro horário ou outra mesa.",
      conflito: true,
      encerrada: false,
    });
  });

  it.each([
    ["criar", 409, "fora-do-horario", /fechada nesse horário/],
    ["chegou", 409, "fora-do-horario", /fora do horário de funcionamento agora/],
    ["criar", 409, "mesas-desligadas", /não usa mesas/],
    ["chegou", 409, "mesas-desligadas", /não usa mesas/],
    ["chegou", 409, "mesa-indisponivel", /Cancele e reserve de novo/],
    ["criar", 404, "nao-encontrada", /Essa mesa não existe mais/],
    ["criar", 400, "invalido", /não pode estar no passado/],
    ["chegou", 403, undefined, /não tem permissão/],
    ["cancelar", 500, undefined, /Tente de novo/],
  ] as const)("%s %i %s", (acao, status, codigo, esperado) => {
    expect(texto(acao, status, codigo)).toMatchObject({ conflito: false, encerrada: false });
    expect(texto(acao, status, codigo).texto).toMatch(esperado);
  });

  it.each([
    ["chegou", 409, "estado-invalido"],
    ["cancelar", 409, "estado-invalido"],
    ["nao-compareceu", 404, "nao-encontrada"],
  ] as const)("says the booking is over for %s %i %s", (acao, status, codigo) => {
    expect(texto(acao, status, codigo).encerrada).toBe(true);
  });
});
