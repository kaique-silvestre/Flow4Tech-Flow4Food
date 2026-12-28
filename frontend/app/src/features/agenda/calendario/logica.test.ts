import { describe, expect, it } from "vitest";
import {
  diasEntre,
  entradaDoSistema,
  formularioDo,
  formularioNovo,
  horario,
  type ItemDoCalendario,
  iconeDoTipo,
  janelaDaVisao,
  mensagemDeErro,
  mover,
  type Ocorrencia,
  paraCorpo,
  podeMarcar,
  porDia,
  rotuloDoTipo,
  situacao,
  situacaoDoSistema,
  somarDias,
  textoDaRecorrencia,
  textoDoLembrete,
  tituloDoPeriodo,
  validar,
} from "./logica";

const oc = (extra: Partial<Ocorrencia> = {}): Ocorrencia => ({
  itemId: "i1",
  tipo: "evento",
  titulo: "Reunião",
  descricao: null,
  data: "2026-11-27",
  diaInteiro: false,
  horaInicio: "09:00",
  horaFim: "10:00",
  cor: null,
  unidadeId: null,
  responsaveis: [],
  recorrente: false,
  dataOriginal: "2026-11-27",
  editada: false,
  concluida: false,
  atrasada: false,
  lembreteMinutos: null,
  visibilidade: "unidade",
  criadoPor: "u-1",
  pedeConfirmacao: false,
  confirmacoes: [],
  ...extra,
});

describe("janelaDaVisao", () => {
  it("draws the whole weeks of the month, Sunday first", () => {
    // November 2026 starts on a Sunday and ends on a Monday: 5 weeks.
    expect(janelaDaVisao("mes", "2026-11-15")).toEqual({ de: "2026-11-01", ate: "2026-12-05" });
    // February 2026 starts on a Sunday and has 28 days: exactly 4 weeks.
    expect(janelaDaVisao("mes", "2026-02-10")).toEqual({ de: "2026-02-01", ate: "2026-02-28" });
  });

  it("is the Sunday-to-Saturday week, the day, or the last 7 and next 30 days", () => {
    expect(janelaDaVisao("semana", "2026-11-27")).toEqual({ de: "2026-11-22", ate: "2026-11-28" });
    expect(janelaDaVisao("dia", "2026-11-27")).toEqual({ de: "2026-11-27", ate: "2026-11-27" });
    expect(janelaDaVisao("lista", "2026-11-27")).toEqual({ de: "2026-11-20", ate: "2026-12-26" });
  });
});

describe("mover", () => {
  it.each([
    ["mes", "2026-11-27", 1, "2026-12-01"],
    ["mes", "2026-01-15", -1, "2025-12-01"],
    ["semana", "2026-11-27", 1, "2026-12-04"],
    ["dia", "2026-03-01", -1, "2026-02-28"],
    ["lista", "2026-11-27", 1, "2026-12-27"],
  ] as const)("%s from %s by %i", (visao, de, sentido, esperado) => {
    expect(mover(visao, de, sentido)).toBe(esperado);
  });

  it("adds days across a change of summer time without moving the day", () => {
    expect(somarDias("2026-10-31", 1)).toBe("2026-11-01");
    expect(somarDias("2026-03-07", 1)).toBe("2026-03-08");
  });
});

describe("textos", () => {
  it("names the period", () => {
    expect(tituloDoPeriodo("mes", "2026-11-27")).toBe("Novembro de 2026");
    expect(tituloDoPeriodo("dia", "2026-11-27")).toBe("Sexta-feira, 27 de novembro de 2026");
    expect(tituloDoPeriodo("semana", "2026-11-27")).toBe("22 a 28 de novembro de 2026");
  });

  it("words the hours and the repetition", () => {
    expect(horario(oc())).toBe("09:00 às 10:00");
    expect(horario(oc({ horaFim: null }))).toBe("09:00");
    expect(horario(oc({ diaInteiro: true, horaInicio: null, horaFim: null }))).toBe("Dia inteiro");
    expect(textoDaRecorrencia({ frequencia: "semanal", intervalo: 1 })).toBe("Toda semana");
    expect(textoDaRecorrencia({ frequencia: "diaria", intervalo: 3, terminaEm: "2026-12-31" })).toBe(
      "A cada 3 dia(s), até 31/12/2026",
    );
    expect(textoDaRecorrencia({ frequencia: "mensal", intervalo: "1", ocorrencias: "10" })).toBe("Todo mês, 10 vezes");
  });
});

describe("porDia", () => {
  it("groups by day with all-day first, then by hour", () => {
    const dias = porDia([
      oc({ itemId: "a", titulo: "B", horaInicio: "14:00" }),
      oc({ itemId: "b", titulo: "A", horaInicio: "08:00" }),
      oc({ itemId: "c", titulo: "Z", diaInteiro: true, horaInicio: null }),
      oc({ itemId: "d", data: "2026-11-28" }),
    ]);
    expect([...dias.keys()]).toEqual(["2026-11-27", "2026-11-28"]);
    expect(dias.get("2026-11-27")?.map((o) => o.itemId)).toEqual(["c", "b", "a"]);
  });
});

describe("situacao", () => {
  it("is only for tasks: done, late or pending", () => {
    expect(situacao(oc())).toBeNull();
    expect(situacao(oc({ tipo: "tarefa", concluida: true, atrasada: false }))).toBe("concluida");
    expect(situacao(oc({ tipo: "tarefa", atrasada: true }))).toBe("atrasada");
    expect(situacao(oc({ tipo: "tarefa" }))).toBe("pendente");
  });
});

describe("podeMarcar", () => {
  const tarefa = oc({ tipo: "tarefa", responsaveis: ["conta-1"] });
  it("a manager ticks any task, a responsible one only their own, never an event", () => {
    expect(podeMarcar(tarefa, true, true, "conta-9")).toBe(true);
    expect(podeMarcar(tarefa, false, true, "conta-1")).toBe(true);
    expect(podeMarcar(tarefa, false, true, "conta-9")).toBe(false);
    expect(podeMarcar(tarefa, false, false, "conta-1")).toBe(false);
    expect(podeMarcar(oc({ responsaveis: ["conta-1"] }), true, true, "conta-1")).toBe(false);
    expect(podeMarcar(tarefa, false, true, null)).toBe(false);
  });
});

describe("validar", () => {
  const base = formularioNovo("evento", "2026-11-27", null);

  it("accepts a new event", () => {
    expect(validar({ ...base, titulo: "Jantar" })).toEqual({});
  });

  it("asks for a title, the day and the hours in order", () => {
    expect(validar({ ...base, titulo: " ", data: "" })).toMatchObject({
      titulo: "Dê um título.",
      data: "Escolha o dia.",
    });
    for (const errado of [
      { tipo: "tarefa" as const, horaFim: "09:00" },
      { tipo: "evento" as const, horaFim: "10:00" },
    ]) {
      expect(validar({ ...base, ...errado, titulo: "x", horaInicio: "10:00" }).horaFim).toBe(
        "O fim vem depois do início.",
      );
    }
    expect(validar({ ...base, titulo: "x", horaInicio: "20:00", horaFim: "02:00" })).toEqual({});
    expect(validar({ ...base, titulo: "x", diaInteiro: true, horaInicio: "", horaFim: "" })).toEqual({});
  });

  it("checks the repetition only when it can change", () => {
    const serie = { ...base, titulo: "x", frequencia: "semanal" as const, intervalo: "0" };
    expect(validar(serie).intervalo).toBe("Use de 1 a 99.");
    expect(validar(serie, false)).toEqual({});
    expect(validar({ ...serie, intervalo: "1", termino: "data", terminaEm: "2026-11-01" }).terminaEm).toBeDefined();
    expect(validar({ ...serie, intervalo: "1", termino: "vezes", vezes: "" }).vezes).toBeDefined();
  });
});

describe("paraCorpo", () => {
  it("sends hours only when the day is not whole, and one way of ending a series", () => {
    const f = { ...formularioNovo("evento", "2026-11-27", null), titulo: " Jantar ", frequencia: "diaria" as const };
    expect(paraCorpo({ ...f, termino: "vezes", vezes: "5", terminaEm: "2026-12-31" })).toMatchObject({
      titulo: "Jantar",
      horaInicio: "09:00",
      horaFim: "10:00",
      recorrencia: { frequencia: "diaria", intervalo: 1, ocorrencias: 5 },
    });
    const inteiro = paraCorpo({ ...f, diaInteiro: true, termino: "data", terminaEm: "2026-12-31" });
    expect(inteiro).toMatchObject({ horaInicio: null, horaFim: null, recorrencia: { terminaEm: "2026-12-31" } });
    expect(inteiro.recorrencia).not.toHaveProperty("ocorrencias");
    expect(paraCorpo(f, false).recorrencia).toBeNull();
    expect(paraCorpo(f, true, false)).not.toHaveProperty("daOrganizacao");
    expect(paraCorpo(f)).toHaveProperty("daOrganizacao", false);
  });

  it("makes the creator responsible for a new task and reads an item back", () => {
    expect(formularioNovo("tarefa", "2026-11-27", "conta-1").responsaveis).toEqual(["conta-1"]);
    const item: ItemDoCalendario = {
      id: "i1",
      tipo: "tarefa",
      titulo: "Contar o gelo",
      descricao: null,
      data: "2026-11-01",
      diaInteiro: true,
      horaInicio: null,
      horaFim: null,
      cor: "#16a34a",
      unidadeId: null,
      daOrganizacao: true,
      recorrencia: { frequencia: "semanal", intervalo: 2, terminaEm: "2026-12-31" },
      concluida: false,
      responsaveis: ["conta-2"],
      versao: 3,
      lembreteMinutos: 30,
      visibilidade: "organizacao",
      criadoPor: "u-1",
      pedeConfirmacao: false,
      confirmacoes: [],
    };
    expect(formularioDo(item)).toMatchObject({
      tipo: "tarefa",
      daOrganizacao: true,
      frequencia: "semanal",
      intervalo: "2",
      termino: "data",
      terminaEm: "2026-12-31",
      data: "2026-11-01",
    });
    expect(formularioDo(item, "2026-11-15").data).toBe("2026-11-15");
  });
});

describe("mensagemDeErro", () => {
  it("never says why a right was refused", () => {
    expect(mensagemDeErro(403, undefined)).toBe("Você não tem permissão para isso.");
    expect(mensagemDeErro(409, "versao-desatualizada")).toMatch(/alterado por outra pessoa/);
    expect(mensagemDeErro(400, "invalido")).toMatch(/Confira os campos/);
    expect(mensagemDeErro(500, undefined)).toMatch(/Tente de novo/);
  });
});

describe("camadas do sistema", () => {
  it("carries a system item in the shape the views draw, never rescheduleable or recurring", () => {
    const e = entradaDoSistema({
      camada: "pagamentos",
      origem: "conta-pagar",
      origemId: "cp1",
      titulo: "Aluguel",
      data: "2026-11-27",
      horaInicio: null,
      situacao: "aberta",
      valorCentavos: 1000,
      pagoCentavos: 0,
      reagendavel: false,
    });
    expect(e).toMatchObject({ tipo: "pagamento", diaInteiro: true, recorrente: false, concluida: false });
    expect(rotuloDoTipo(e)).toBe("Pagamento");
    expect(iconeDoTipo(e)).toBe("wallet");
    expect(iconeDoTipo({ tipo: "entrega" })).toBe("menu-compras");
    expect(iconeDoTipo({ tipo: "caixa" })).toBe("menu-caixa");
    expect(e.sistema && situacaoDoSistema(e.sistema)).toBe("Em aberto");
  });

  it("sends no reminder unless one is chosen, and reads it back", () => {
    expect(paraCorpo(formularioNovo("evento", "2026-11-27", null)).lembreteMinutos).toBeNull();
    expect(paraCorpo({ ...formularioNovo("evento", "2026-11-27", null), lembrete: "15" }).lembreteMinutos).toBe(15);
    expect(textoDoLembrete(0)).toBe("na hora");
    expect(textoDoLembrete(60)).toBe("1 hora antes");
  });

  it("sends the visibility and the confirmation request, and counts days between dates", () => {
    const f = { ...formularioNovo("tarefa", "2026-11-27", "c1", "pessoal"), pedeConfirmacao: true };
    expect(paraCorpo(f)).toMatchObject({ visibilidade: "pessoal", pedeConfirmacao: true });
    expect(paraCorpo(f, true, false)).not.toHaveProperty("visibilidade");
    expect(paraCorpo({ ...f, responsaveis: [] }).pedeConfirmacao).toBe(false);
    expect(diasEntre("2026-11-27", "2026-12-02")).toBe(5);
    expect(diasEntre("2026-11-27", "2026-11-20")).toBe(-7);
  });
});
