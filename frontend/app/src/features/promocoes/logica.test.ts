import { describe, expect, it } from "vitest";
import {
  conflitos,
  corpoDeAlteracao,
  corpoDeAtivacao,
  corpoDeCriacao,
  type Formulario,
  formularioDaRegra,
  formularioNovo,
  mensagemDeErro,
  type Regra,
  situacao,
  textoDaOferta,
  textoDeQuando,
  textoDosProdutos,
  validar,
} from "./logica";

/** An instant on the device's wall clock, so the expectations hold in any time zone. */
const local = (ano: number, mes: number, dia: number, hora = 0, minuto = 0) =>
  new Date(ano, mes - 1, dia, hora, minuto);
const iso = (...partes: Parameters<typeof local>) => local(...partes).toISOString();

const regra = (extra: Partial<Regra> = {}): Regra => ({
  id: "r1",
  nome: "Happy hour",
  tipo: "percentual",
  percentual: 20,
  valorCentavos: null,
  todasAsUnidades: true,
  ativo: true,
  validoDe: null,
  validoAte: null,
  dias: [0, 1, 2, 3, 4, 5, 6],
  horaInicio: null,
  horaFim: null,
  versao: 1,
  produtos: [{ produtoId: "chope", quantidade: 1 }],
  ...extra,
});

// 2026-12-04 is a Friday.
describe("situacao", () => {
  it("is turned off before anything else", () => {
    expect(situacao(regra({ ativo: false, validoAte: iso(2020, 1, 1) }), local(2026, 12, 4))).toBe("desativada");
  });

  it("is ended from validoAte on (exclusive) and scheduled before validoDe", () => {
    const r = regra({ validoDe: iso(2026, 12, 4), validoAte: iso(2026, 12, 5) });
    expect(situacao(r, local(2026, 12, 3, 23, 59))).toBe("agendada");
    expect(situacao(r, local(2026, 12, 4))).toBe("agora");
    expect(situacao(r, local(2026, 12, 5))).toBe("encerrada");
  });

  it("is out of the window on another day or hour", () => {
    const r = regra({ dias: [5], horaInicio: "17:00", horaFim: "19:00" });
    expect(situacao(r, local(2026, 12, 4, 17))).toBe("agora");
    expect(situacao(r, local(2026, 12, 4, 19))).toBe("fora");
    expect(situacao(r, local(2026, 12, 5, 18))).toBe("fora");
  });

  it("gives a window that crosses midnight to the day it started", () => {
    const sexta = regra({ dias: [5], horaInicio: "22:00", horaFim: "02:00" });
    expect(situacao(sexta, local(2026, 12, 5, 1))).toBe("agora");
    expect(situacao(sexta, local(2026, 12, 4, 1))).toBe("fora");
    expect(situacao(sexta, local(2026, 12, 4, 23))).toBe("agora");
    expect(situacao(sexta, local(2026, 12, 5, 23))).toBe("fora");
  });
});

const cardapio = [
  { id: "chope", nome: "Chope 300 ml", precoCentavos: 1200 },
  { id: "batata", nome: "Batata frita", precoCentavos: 3000 },
  { id: "bolinho", nome: "Bolinho", precoCentavos: 2500 },
  { id: "agua", nome: "Água", precoCentavos: 500 },
];

describe("what the list reads about a rule", () => {
  it("says the offer by type, and what a combo saves when the table price is known", () => {
    expect(textoDaOferta(regra({ percentual: 12.5 }), cardapio)).toEqual({ valor: "12,5%", nota: "de desconto" });
    expect(textoDaOferta(regra({ tipo: "valor", percentual: null, valorCentavos: 600 }), cardapio)).toEqual({
      valor: "R$\u00a06,00",
      nota: "de desconto por unidade",
    });
    const combo = regra({
      tipo: "combo",
      percentual: null,
      valorCentavos: 4400,
      produtos: [
        { produtoId: "chope", quantidade: 2 },
        { produtoId: "batata", quantidade: 1 },
      ],
    });
    expect(textoDaOferta(combo, cardapio)).toEqual({ valor: "R$\u00a044,00", nota: "economiza R$\u00a010,00" });
    expect(textoDaOferta(combo, [])).toEqual({ valor: "R$\u00a044,00", nota: "preço fechado" });
  });

  it("lists the products: a combo with its quantities, a discount by count with the first three", () => {
    const combo = regra({
      tipo: "combo",
      produtos: [
        { produtoId: "chope", quantidade: 2 },
        { produtoId: "sumiu", quantidade: 1 },
      ],
    });
    expect(textoDosProdutos(combo, cardapio)).toBe("2× Chope 300 ml + produto fora do cardápio");
    const quatro = regra({ produtos: cardapio.map((p) => ({ produtoId: p.id, quantidade: 1 })) });
    expect(textoDosProdutos(quatro, cardapio)).toBe("4 produtos: Chope 300 ml, Batata frita, Bolinho…");
    expect(textoDosProdutos(regra(), cardapio)).toBe("1 produto: Chope 300 ml");
    // The menu is not there (loading, or the profile cannot read it): only the count, never a false "fora do cardápio".
    expect(textoDosProdutos(regra(), undefined)).toBe("1 produto");
    expect(textoDosProdutos(combo, undefined)).toBe("3 itens no combo");
  });

  it("says when a one-off rule holds", () => {
    const umDia = regra({ validoDe: iso(2026, 12, 4), validoAte: iso(2026, 12, 5) });
    expect(textoDeQuando(umDia)).toBe("Pontual · 04/12/2026 · o dia todo");
    const periodo = regra({
      validoDe: iso(2026, 12, 4),
      validoAte: iso(2026, 12, 8),
      horaInicio: "17:00",
      horaFim: "19:00",
    });
    expect(textoDeQuando(periodo)).toBe("Pontual · 04/12/2026 a 07/12/2026 · das 17:00 às 19:00");
  });

  it("says when a recurring rule repeats, from when and until when", () => {
    expect(textoDeQuando(regra({ dias: [1, 2, 3, 4, 5], horaInicio: "22:00", horaFim: "02:00" }))).toBe(
      "Recorrente · seg a sex · das 22:00 às 02:00 do dia seguinte · sem data final",
    );
    expect(textoDeQuando(regra({ dias: [5, 6], validoDe: iso(2026, 12, 4), validoAte: iso(2027, 1, 1) }))).toBe(
      "Recorrente · sex e sáb · o dia todo · desde 04/12/2026 · até 31/12/2026",
    );
    expect(textoDeQuando(regra())).toBe("Recorrente · todos os dias · o dia todo · sem data final");
    expect(textoDeQuando(regra({ dias: [0, 6] }))).toContain("sáb e dom");
    expect(textoDeQuando(regra({ dias: [1, 3, 5] }))).toContain("seg, qua e sex");
  });
});

describe("the form of a rule", () => {
  const preenchido = (extra: Partial<Formulario> = {}): Formulario => ({
    ...formularioNovo("percentual"),
    nome: "  Happy hour  ",
    percentual: "12,5",
    quantidades: { chope: 1 },
    ...extra,
  });

  it("starts recurring on weekdays, every unit, turned on", () => {
    expect(formularioNovo("combo")).toMatchObject({
      tipo: "combo",
      quando: "recorrente",
      dias: [1, 2, 3, 4, 5],
      todasAsUnidades: true,
      ativo: true,
    });
  });

  it("creates a recurring percent rule: no unit, no computed amount", () => {
    expect(corpoDeCriacao(preenchido({ comHorario: true, horaInicio: "17:00", horaFim: "19:00" }))).toEqual({
      nome: "Happy hour",
      tipo: "percentual",
      percentual: 12.5,
      valorCentavos: null,
      todasAsUnidades: true,
      ativo: true,
      validoDe: null,
      validoAte: null,
      diasDaSemana: [1, 2, 3, 4, 5],
      horaInicio: "17:00",
      horaFim: "19:00",
      produtos: [{ produtoId: "chope", quantidade: 1 }],
    });
  });

  it("creates a one-day combo: the period closes at the next midnight and has every weekday", () => {
    const corpo = corpoDeCriacao(
      preenchido({
        tipo: "combo",
        centavos: "4400",
        quantidades: { chope: 2, batata: 1, zerado: 0 },
        quando: "pontual",
        primeiro: "2026-12-31",
        todasAsUnidades: false,
      }),
    );
    expect(corpo).toMatchObject({
      percentual: null,
      valorCentavos: 4400,
      todasAsUnidades: false,
      validoDe: iso(2026, 12, 31),
      validoAte: iso(2027, 1, 1),
      diasDaSemana: [0, 1, 2, 3, 4, 5, 6],
      horaInicio: null,
      produtos: [
        { produtoId: "chope", quantidade: 2 },
        { produtoId: "batata", quantidade: 1 },
      ],
    });
  });

  it("lets the last night of a window past midnight run to its end, and starts at the first start", () => {
    const corpo = corpoDeCriacao(
      preenchido({
        quando: "pontual",
        primeiro: "2026-12-04",
        ultimo: "2026-12-05",
        comHorario: true,
        horaInicio: "22:00",
        horaFim: "02:00",
      }),
    );
    expect(corpo.validoDe).toBe(iso(2026, 12, 4, 22));
    expect(corpo.validoAte).toBe(iso(2026, 12, 6, 2));
  });

  it("reads a stored rule back into the same days", () => {
    const f = formularioDaRegra(
      regra({
        validoDe: iso(2026, 12, 4, 22),
        validoAte: iso(2026, 12, 6, 2),
        horaInicio: "22:00",
        horaFim: "02:00",
      }),
    );
    expect(f).toMatchObject({ quando: "pontual", primeiro: "2026-12-04", ultimo: "2026-12-05", comHorario: true });
    const umDia = formularioDaRegra(regra({ validoDe: iso(2026, 12, 4), validoAte: iso(2026, 12, 5) }));
    expect(umDia).toMatchObject({ primeiro: "2026-12-04", ultimo: "" });
    expect(formularioDaRegra(regra({ percentual: 12.5 })).percentual).toBe("12,5");
    expect(formularioDaRegra(regra({ tipo: "valor", percentual: null, valorCentavos: 600 })).centavos).toBe("600");
  });

  it("keeps the stored instants, to the second, while the dates are not edited", () => {
    // Written by another client: not at a day boundary.
    const base = regra({ validoDe: "2026-12-04T14:37:12.000Z", validoAte: "2026-12-20T09:05:00.000Z", versao: 7 });
    const corpo = corpoDeAlteracao({ ...formularioDaRegra(base), nome: "Outro nome" }, base);
    expect(corpo).toMatchObject({ versao: 7, nome: "Outro nome", validoDe: base.validoDe, validoAte: base.validoAte });
    expect(corpo).not.toHaveProperty("tipo");
    expect(corpo).not.toHaveProperty("produtos");
    const mudado = corpoDeAlteracao({ ...formularioDaRegra(base), ultimo: "2026-12-31" }, base);
    expect(mudado.validoAte).toBe(iso(2027, 1, 1));
  });

  it("turns a rule on or off sending it exactly as stored", () => {
    const base = regra({ versao: 3, todasAsUnidades: false, dias: [5], horaInicio: "17:00", horaFim: "19:00" });
    expect(corpoDeAtivacao(base, false)).toEqual({
      versao: 3,
      nome: "Happy hour",
      percentual: 20,
      valorCentavos: null,
      todasAsUnidades: false,
      ativo: false,
      validoDe: null,
      validoAte: null,
      diasDaSemana: [5],
      horaInicio: "17:00",
      horaFim: "19:00",
    });
  });

  it("accepts a filled form", () => {
    expect(validar(preenchido(), true)).toEqual({});
  });

  it("asks for name, discount, product and day before sending", () => {
    expect(validar({ ...formularioNovo("percentual"), dias: [] }, true)).toEqual({
      nome: "Dê um nome à regra.",
      desconto: "Informe um percentual acima de 0 e até 100, com até 2 casas.",
      produtos: "Escolha ao menos um produto.",
      dias: "Marque ao menos um dia da semana.",
    });
  });

  it.each(["0", "100,01", "10,555", "abc", ""])("refuses the percent %j", (percentual) => {
    expect(validar(preenchido({ percentual }), true).desconto).toBeDefined();
  });

  it("asks a combo for two units and a price, and caps the products at 20", () => {
    const combo = preenchido({ tipo: "combo", quantidades: { chope: 1 } });
    expect(validar(combo, true)).toEqual({
      desconto: "Informe o preço do combo.",
      produtos: "O combo precisa de 2 unidades ou mais.",
    });
    const muitos = Object.fromEntries(Array.from({ length: 21 }, (_, i) => [`p${i}`, 1]));
    expect(validar(preenchido({ quantidades: muitos }), true).produtos).toBe("São até 20 produtos por regra.");
  });

  it("does not ask for products when editing (they are fixed)", () => {
    expect(validar(preenchido({ quantidades: {} }), false)).toEqual({});
  });

  it("checks the dates and the hours", () => {
    expect(validar(preenchido({ quando: "pontual" }), true).primeiro).toBe("Informe o dia.");
    expect(validar(preenchido({ quando: "pontual", primeiro: "2026-12-05", ultimo: "2026-12-04" }), true).ultimo).toBe(
      "A data final vem antes da inicial.",
    );
    expect(validar(preenchido({ primeiro: "2026-12-05", ultimo: "2026-12-04" }), true).ultimo).toBeDefined();
    expect(validar(preenchido({ comHorario: true, horaInicio: "17:00" }), true).horario).toBe(
      "Informe o horário de início e de fim.",
    );
    expect(validar(preenchido({ comHorario: true, horaInicio: "17:00", horaFim: "17:00" }), true).horario).toBe(
      "Início e fim do horário não podem ser iguais.",
    );
  });

  it("words each refusal of the server without ever showing the code", () => {
    expect(mensagemDeErro(403, undefined)).toBe("Você não tem permissão para isso.");
    expect(mensagemDeErro(400, "produto-invalido")).toBe(
      "Um dos produtos não existe mais no cardápio. Escolha de novo.",
    );
    expect(mensagemDeErro(404, "nao-encontrada")).toBe("Esta regra não está mais disponível nesta unidade.");
    expect(mensagemDeErro(400, "invalido")).toBe("O servidor não aceitou a regra. Confira os campos.");
    expect(mensagemDeErro(500, undefined)).toBe("Não foi possível salvar. Tente de novo.");
  });
});

describe("conflitos", () => {
  const agora = local(2026, 12, 1, 12);
  const ids = (outras: Regra[], alvo = regra()) => conflitos(alvo, outras, agora).map((r) => r.id);

  it("names another turned-on rule of the same product that can hold at the same time", () => {
    expect(ids([regra({ id: "r2" })])).toEqual(["r2"]);
  });

  it("ignores itself, rules turned off or ended, and rules of other products", () => {
    expect(
      ids([
        regra(),
        regra({ id: "off", ativo: false }),
        regra({ id: "fim", validoAte: iso(2026, 11, 1) }),
        regra({ id: "outro", produtos: [{ produtoId: "agua", quantidade: 1 }] }),
      ]),
    ).toEqual([]);
    expect(ids([regra({ id: "r2" })], regra({ ativo: false }))).toEqual([]);
  });

  it("needs the validity periods to meet", () => {
    const antes = regra({ validoDe: iso(2026, 12, 4), validoAte: iso(2026, 12, 5) });
    expect(ids([regra({ id: "r2", validoDe: iso(2026, 12, 5) })], antes)).toEqual([]);
    expect(ids([regra({ id: "r2", validoDe: iso(2026, 12, 4, 23) })], antes)).toEqual(["r2"]);
  });

  it("needs days and hours to meet, midnight included", () => {
    const sexta = regra({ dias: [5], horaInicio: "22:00", horaFim: "02:00" });
    expect(ids([regra({ id: "sab", dias: [6], horaInicio: "01:00", horaFim: "03:00" })], sexta)).toEqual(["sab"]);
    expect(ids([regra({ id: "sab", dias: [6], horaInicio: "02:00", horaFim: "03:00" })], sexta)).toEqual([]);
    expect(ids([regra({ id: "sex", dias: [5], horaInicio: "01:00", horaFim: "03:00" })], sexta)).toEqual([]);
    expect(ids([regra({ id: "sex", dias: [5], horaInicio: "23:00", horaFim: "23:30" })], sexta)).toEqual(["sex"]);
    expect(ids([regra({ id: "qui", dias: [4] })], sexta)).toEqual([]);
    // Saturday all day meets the tail of Friday night.
    expect(ids([regra({ id: "sab", dias: [6] })], sexta)).toEqual(["sab"]);
    // Saturday night into Sunday morning wraps the week.
    const sabado = regra({ dias: [6], horaInicio: "23:00", horaFim: "01:00" });
    expect(ids([regra({ id: "dom", dias: [0], horaInicio: "00:30", horaFim: "02:00" })], sabado)).toEqual(["dom"]);
  });

  it("looks only at the weekdays a short period really has", () => {
    // Monday 7 December only: a Saturday rule never meets it.
    const segunda = regra({ validoDe: iso(2026, 12, 7), validoAte: iso(2026, 12, 8) });
    expect(ids([regra({ id: "sab", dias: [6] })], segunda)).toEqual([]);
    expect(ids([regra({ id: "seg", dias: [1] })], segunda)).toEqual(["seg"]);
  });
});
