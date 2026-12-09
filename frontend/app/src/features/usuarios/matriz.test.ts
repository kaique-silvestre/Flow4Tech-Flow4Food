import { describe, expect, it } from "vitest";
import {
  agruparPermissoes,
  alterar,
  aplicar,
  type Coluna,
  camposDeLimite,
  edicaoDe,
  erroDoPercentual,
  nomeDoPerfil,
  type Rascunho,
  type Regra,
  situacaoNoPerfil,
  textoDosLimites,
} from "./matriz";

const regra = (permissao: string, extra: Partial<Regra> = {}): Regra => ({
  efeito: "allow",
  permissao,
  unidadeDaRegraId: null,
  maxPercentual: null,
  maxValorCentavos: null,
  tetoDiarioCentavos: null,
  ...extra,
});

const coluna = (regras: Regra[], extra: Partial<Coluna> = {}): Coluna => ({
  chave: "p1",
  nome: "Turno",
  id: "p1",
  editavel: true,
  modelo: null,
  acompanhaModelo: false,
  ativo: true,
  bloqueado: false,
  regras,
  ...extra,
});

describe("what a profile says about a permission", () => {
  const situacao = (regras: Regra[], permissao = "comanda:desconto") => {
    const c = coluna(regras);
    return situacaoNoPerfil(c, [c], permissao).estado;
  };

  it("is granted, restricted, blocked or absent, with a block beating any allow", () => {
    expect(situacao([])).toBe("nao");
    expect(situacao([regra("comanda:desconto")])).toBe("concedida");
    expect(situacao([regra("comanda:desconto", { maxPercentual: 10 })])).toBe("restrita");
    expect(situacao([regra("comanda:desconto", { tetoDiarioCentavos: "500" })])).toBe("restrita");
    expect(situacao([regra("comanda:desconto"), regra("comanda:desconto", { efeito: "deny" })])).toBe("bloqueada");
    // An allow without limits wins over a limited one, as the engine does.
    expect(situacao([regra("comanda:desconto", { maxValorCentavos: 100 }), regra("comanda:desconto")])).toBe(
      "concedida",
    );
  });

  it("is restricted when a rule of one unit changes the answer", () => {
    expect(situacao([regra("comanda:desconto", { unidadeDaRegraId: "u1" })])).toBe("restrita");
    expect(
      situacao([regra("comanda:desconto"), regra("comanda:desconto", { efeito: "deny", unidadeDaRegraId: "u1" })]),
    ).toBe("restrita");
    expect(situacao([regra("comanda:desconto", { efeito: "deny", unidadeDaRegraId: "u1" })])).toBe("nao");
  });

  it("adds the rules of the profile it follows, and says where they come from", () => {
    const base = coluna([regra("caixa:abrir")], { chave: "base", id: "base", nome: "Base" });
    const segue = coluna([regra("produto:ver")], { modelo: "base", acompanhaModelo: true });
    const copia = coluna([], { modelo: "base", acompanhaModelo: false });

    expect(situacaoNoPerfil(segue, [base, segue], "caixa:abrir")).toEqual({ estado: "concedida", herdadaDe: base });
    expect(situacaoNoPerfil(segue, [base, segue], "produto:ver")).toEqual({ estado: "concedida", herdadaDe: null });
    expect(situacaoNoPerfil(copia, [base, copia], "caixa:abrir")).toEqual({ estado: "nao", herdadaDe: null });
  });
});

describe("matriz rows", () => {
  it("groups the catalog by area with Portuguese names, and keeps an unknown permission by its key", () => {
    const grupos = agruparPermissoes(["caixa:abrir", "comanda:desconto", "evento:contar", "pagamento:estornar"], "");

    expect(grupos.map((g) => g.grupo)).toEqual(["Comandas", "Pagamentos", "Caixa", "Outras"]);
    expect(grupos[0]?.linhas).toEqual([{ chave: "comanda:desconto", rotulo: "Aplicar desconto" }]);
    expect(grupos[3]?.linhas).toEqual([{ chave: "evento:contar", rotulo: "evento:contar" }]);
  });

  it("searches by name or key, ignoring case and accents, and drops empty groups", () => {
    const todas = ["cardapio:preco-alterar", "comanda:desconto", "produto:ver"];

    expect(agruparPermissoes(todas, "PRECO").flatMap((g) => g.linhas.map((l) => l.chave))).toEqual([
      "cardapio:preco-alterar",
    ]);
    expect(agruparPermissoes(todas, "comanda:desc").map((g) => g.grupo)).toEqual(["Comandas"]);
    expect(agruparPermissoes(todas, "xyz")).toEqual([]);
  });
});

describe("profile names", () => {
  it("shows a read-only profile, which the server names by its key, with a capital; a custom name stays as typed", () => {
    expect(nomeDoPerfil({ nome: "conta", editavel: false })).toBe("Conta");
    expect(nomeDoPerfil({ nome: "garçom da noite", editavel: true })).toBe("garçom da noite");
  });
});

describe("limits", () => {
  it("are offered only where the server measures an amount: any other limit would deny the action every time", () => {
    for (const p of ["comanda:desconto", "cardapio:preco-alterar"]) {
      expect(camposDeLimite(p)).toEqual(["percentual", "valor", "teto"]);
    }
    for (const p of ["comanda:cortesia", "comanda:brinde", "pagamento:estornar"]) {
      expect(camposDeLimite(p)).toEqual(["valor", "teto"]);
    }
    for (const p of ["caixa:sangria", "caixa:suprimento", "caixa:aprovar-diferenca"]) {
      expect(camposDeLimite(p)).toEqual(["valor", "teto"]);
    }
    expect(camposDeLimite("comanda:ver")).toEqual([]);
  });

  it("are told in words, with money formatted from cents", () => {
    const texto = textoDosLimites({ conceder: true, percentual: "12,5", valor: "15000", teto: "50000" });
    expect(texto.replace(/\s/g, " ")).toBe("até 12,5% · até R$ 150,00 por vez · teto de R$ 500,00 por dia");
    expect(textoDosLimites({ conceder: true, percentual: "", valor: "", teto: "" })).toBe("");
  });

  it("accept an empty percent or 0 to 100, with a comma or a point", () => {
    // "12," is what the field holds while the person is typing the decimals.
    for (const ok of ["", "0", "12,", "12,5", "12.55", "100"]) {
      expect(erroDoPercentual(ok)).toBeUndefined();
    }
    for (const ruim of ["101", "-1", "abc", "1,234", ","]) {
      expect(erroDoPercentual(ruim)).toBe("Use um número de 0 a 100.");
    }
  });
});

describe("editing a profile", () => {
  const catalogo = ["caixa:sangria", "comanda:desconto", "comanda:ver", "produto:ver"];
  const originais = [
    regra("comanda:ver", { unidadeDaRegraId: "u1" }),
    regra("comanda:desconto", { maxPercentual: "12.5", maxValorCentavos: 15000 }),
    regra("produto:ver", { efeito: "deny" }),
  ];
  const mudar = (rascunho: Rascunho, permissao: string, mudanca: Parameters<typeof alterar>[3]) =>
    alterar(rascunho, originais, permissao, mudanca);

  it("reads the box and the limits from the profile's own rules", () => {
    expect(edicaoDe(originais, "comanda:desconto")).toEqual({
      conceder: true,
      percentual: "12,5",
      valor: "15000",
      teto: "",
    });
    expect(edicaoDe(originais, "comanda:ver").conceder).toBe(true);
    expect(edicaoDe(originais, "produto:ver").conceder).toBe(false);
    expect(edicaoDe(originais, "caixa:sangria").conceder).toBe(false);
  });

  it("forgets a change that goes back to what is saved", () => {
    const um = mudar({}, "caixa:sangria", { conceder: true });
    expect(Object.keys(um)).toEqual(["caixa:sangria"]);
    expect(mudar(um, "caixa:sangria", { conceder: false })).toEqual({});
    const limite = mudar({}, "comanda:desconto", { percentual: "20" });
    expect(mudar(limite, "comanda:desconto", { percentual: "12,5" })).toEqual({});
  });

  it("sends back untouched rules exactly as read, units and blocks included", () => {
    expect(aplicar(originais, mudar({}, "caixa:sangria", { conceder: true, valor: "5000" }), catalogo)).toEqual([
      ...originais,
      regra("caixa:sangria", { maxValorCentavos: 5000 }),
    ]);
  });

  it("replaces the limits of the whole organization and clears an emptied one", () => {
    const novas = aplicar(originais, mudar({}, "comanda:desconto", { percentual: "7,5", valor: "" }), catalogo);

    expect(novas.filter((r) => r.permissao === "comanda:desconto")).toEqual([
      regra("comanda:desconto", { maxPercentual: 7.5 }),
    ]);
  });

  it("takes away every allow, of any unit, when the box is cleared", () => {
    expect(aplicar(originais, mudar({}, "comanda:ver", { conceder: false }), catalogo)).toEqual(originais.slice(1));
  });

  it("lifts the organization block when the box is ticked, and keeps a unit's block", () => {
    const comBloqueio = [...originais, regra("produto:ver", { efeito: "deny", unidadeDaRegraId: "u2" })];
    const rascunho = alterar({}, comBloqueio, "produto:ver", { conceder: true });

    expect(aplicar(comBloqueio, rascunho, catalogo).filter((r) => r.permissao === "produto:ver")).toEqual([
      regra("produto:ver", { efeito: "deny", unidadeDaRegraId: "u2" }),
      regra("produto:ver"),
    ]);
  });

  it("drops a rule of a permission the catalog no longer has: the server would refuse the whole save", () => {
    expect(aplicar([...originais, regra("antiga:coisa")], {}, catalogo)).toEqual(originais);
  });
});
