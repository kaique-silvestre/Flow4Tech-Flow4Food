import { describe, expect, it } from "vitest";
import {
  contaEmUso,
  diaDoVoucher,
  erroDoLimite,
  erroDoRecebimento,
  erroDoVoucher,
  filtrarPorNome,
  linhaDoExtrato,
  mensagemDoFiado,
  mensagemDoVoucher,
  metodosParaQuitar,
  saldoParaUsar,
  situacaoDoFiado,
  situacaoDoVoucher,
  totaisDoFiado,
} from "./credito";

/** formatBRL separates "R$" with a non-breaking space. */
const comEspaco = (texto: string | null | undefined) => texto?.replace(/\u00a0/g, " ");

const conta = (nome: string, limiteCentavos: number, dividaCentavos: number) => ({
  nome,
  limiteCentavos,
  dividaCentavos,
});

describe("store credit: what the list says", () => {
  it("words the situation: over the limit, open or settled", () => {
    expect(situacaoDoFiado(conta("a", 10000, 12000))).toEqual({ tom: "warning", texto: "Acima do limite" });
    expect(situacaoDoFiado(conta("a", 10000, 10000))).toEqual({ tom: "warning", texto: "Em aberto" });
    expect(situacaoDoFiado(conta("a", 10000, 0))).toEqual({ tom: "success", texto: "Em dia" });
    expect(situacaoDoFiado(conta("a", 0, 0))).toEqual({ tom: "neutral", texto: "Sem limite" });
  });

  it("adds up what is open and what was granted, counting who owes and who has a limit", () => {
    expect(totaisDoFiado([conta("a", 30000, 12000), conta("b", 20000, 0), conta("c", 0, 500)])).toEqual({
      abertoCentavos: 12500,
      devedores: 2,
      limiteCentavos: 50000,
      comLimite: 2,
    });
  });

  it("filters by name ignoring case and accents", () => {
    const contas = [conta("José Antônio", 1, 0), conta("Dona Maria", 1, 0)];

    expect(filtrarPorNome(contas, "  antonio ").map((c) => c.nome)).toEqual(["José Antônio"]);
    expect(filtrarPorNome(contas, "")).toHaveLength(2);
    expect(filtrarPorNome(contas, "zz")).toEqual([]);
  });

  it("calls the account in use when it has a limit, a debt or a history", () => {
    expect(contaEmUso({ limiteCentavos: 0, dividaCentavos: 0, lancamentos: [] })).toBe(false);
    expect(contaEmUso({ limiteCentavos: 100, dividaCentavos: 0, lancamentos: [] })).toBe(true);
    expect(contaEmUso({ limiteCentavos: 0, dividaCentavos: 100, lancamentos: [] })).toBe(true);
    expect(contaEmUso({ limiteCentavos: 0, dividaCentavos: 0, lancamentos: [{}] })).toBe(true);
  });
});

describe("store credit: the statement", () => {
  const lancamento = (tipo: string, valorCentavos: number, metodoNome: string | null = null) => ({
    tipo,
    valorCentavos,
    dividaAposCentavos: 7000,
    metodoNome,
    // Without an offset: read as local time, so the words do not depend on the machine's zone.
    registradoEm: "2026-11-26T18:30:00",
  });

  it("words each change with its sign, the method and what was left", () => {
    const venda = linhaDoExtrato(lancamento("venda", 12000));
    expect(venda.titulo).toBe("Venda fiada");
    expect(comEspaco(venda.valor)).toBe("R$ 120,00");
    expect(comEspaco(venda.detalhe)).toBe("26/11/2026, 18:30 · em aberto depois: R$ 70,00");

    const pago = linhaDoExtrato(lancamento("recebimento", -3000, "Pix"));
    expect(pago.titulo).toBe("Pagamento recebido");
    expect(comEspaco(pago.valor)).toBe("−R$ 30,00");
    expect(comEspaco(pago.detalhe)).toBe("26/11/2026, 18:30 · Pix · em aberto depois: R$ 70,00");

    expect(linhaDoExtrato(lancamento("estorno", -100)).titulo).toBe("Estorno de venda");
    expect(linhaDoExtrato(lancamento("ajuste", 100)).titulo).toBe("Lançamento");
  });
});

describe("store credit: settling and the limit", () => {
  it("offers the active methods that are neither credit nor voucher, in the order of the organization", () => {
    const metodo = (id: string, chave: string | null, ativo: boolean, ordem: number) => ({
      id,
      chave,
      nome: id,
      ativo,
      ordem,
    });

    const lista = metodosParaQuitar([
      metodo("fiado", "conta-credito", true, 1),
      metodo("voucher", "vale", true, 2),
      metodo("pix", "pix", true, 4),
      metodo("cheque", null, true, 5),
      metodo("debito", "debito", false, 3),
      metodo("dinheiro", "dinheiro", true, 0),
    ]);

    expect(lista.map((m) => m.id)).toEqual(["dinheiro", "pix", "cheque"]);
  });

  it("accepts from one cent up to the debt", () => {
    expect(erroDoRecebimento("", 5000)).toBe("Informe o valor.");
    expect(erroDoRecebimento("0", 5000)).toBe("Informe o valor.");
    expect(erroDoRecebimento("1", 5000)).toBeNull();
    expect(erroDoRecebimento("5000", 5000)).toBeNull();
    expect(comEspaco(erroDoRecebimento("5001", 5000))).toBe("O valor passa do que está em aberto (R$ 50,00).");
  });

  it("takes a limit from zero to R$ 1.000.000,00, but a first one above zero", () => {
    expect(erroDoLimite("", false)).toBe("Informe o limite.");
    expect(erroDoLimite("0", false)).toBeNull();
    expect(erroDoLimite("0", true)).toBe("Informe um limite maior que zero.");
    expect(erroDoLimite("100000000", true)).toBeNull();
    expect(comEspaco(erroDoLimite("100000001", true))).toBe("O máximo é R$ 1.000.000,00.");
  });

  it("words each refusal, and a 403 never says why", () => {
    expect(mensagemDoFiado(403, undefined)).toBe("Você não tem permissão para isso.");
    expect(mensagemDoFiado(409, "excede-divida")).toBe("O valor passa do que está em aberto. Confira o saldo.");
    expect(mensagemDoFiado(409, "caixa-fechado")).toBe("Não há turno de caixa aberto. Abra o caixa para receber.");
    expect(mensagemDoFiado(409, "metodo-inativo")).toBe("Esta forma de pagamento foi desativada. Escolha outra.");
    expect(mensagemDoFiado(409, "metodo-invalido")).toBe("Esta forma de pagamento não quita fiado. Escolha outra.");
    expect(mensagemDoFiado(409, "cliente-indisponivel")).toBe(
      "Sem consentimento vigente, o limite deste cliente não pode aumentar.",
    );
    expect(mensagemDoFiado(404, "cliente-nao-encontrado")).toBe("Cliente não encontrado.");
    expect(mensagemDoFiado(409, "id-em-uso")).toBe(
      "Um recebimento anterior deste envio já foi gravado. Confira o saldo antes de registrar outro.",
    );
    expect(mensagemDoFiado(400, "invalido")).toBe("Confira o valor informado.");
    expect(mensagemDoFiado(500, undefined)).toBe("Não foi possível concluir. Tente de novo.");
  });
});

describe("vouchers", () => {
  const voucher = (saldoCentavos: number, vencido = false) => ({ emitidoCentavos: 5000, saldoCentavos, vencido });

  it("words the situation of a voucher; a spent one is spent even after its day", () => {
    expect(situacaoDoVoucher(voucher(5000))).toEqual({ tom: "success", texto: "Disponível" });
    expect(situacaoDoVoucher(voucher(100))).toEqual({ tom: "success", texto: "Usado em parte" });
    expect(situacaoDoVoucher(voucher(0, true))).toEqual({ tom: "neutral", texto: "Usado" });
    expect(situacaoDoVoucher(voucher(100, true))).toEqual({ tom: "alert", texto: "Vencido" });
  });

  it("counts only what can still be spent", () => {
    expect(saldoParaUsar([voucher(5000), voucher(120), voucher(900, true), voucher(0)])).toBe(5120);
  });

  it("shows the calendar day as it was written, without a time zone moving it", () => {
    expect(diaDoVoucher("2026-12-01")).toBe("01/12/2026");
    expect(diaDoVoucher(null)).toBe("Sem validade");
  });

  it("asks for a value and a reason; the date is optional and judged by the server", () => {
    expect(erroDoVoucher("", "")).toEqual({ valor: "Informe o valor.", motivo: "Diga o motivo." });
    const demais = erroDoVoucher("100000001", "  ");
    expect(comEspaco(demais.valor)).toBe("O máximo é R$ 1.000.000,00.");
    expect(demais.motivo).toBe("Diga o motivo.");
    expect(erroDoVoucher("1", "Aniversário")).toEqual({});
  });

  it("words each refusal of an issue", () => {
    expect(mensagemDoVoucher(403, undefined)).toBe("Você não tem permissão para isso.");
    expect(mensagemDoVoucher(400, "validade-passada")).toBe("A validade não pode ser anterior a hoje.");
    expect(mensagemDoVoucher(400, "invalido")).toBe("Confira o valor, a validade e o motivo.");
    expect(mensagemDoVoucher(409, "cliente-indisponivel")).toBe(
      "Sem consentimento vigente, o cliente não recebe voucher.",
    );
    expect(mensagemDoVoucher(404, "cliente-nao-encontrado")).toBe("Cliente não encontrado.");
    expect(mensagemDoVoucher(409, "id-em-uso")).toBe(
      "Um voucher deste envio já foi emitido. Confira a lista antes de emitir outro.",
    );
    expect(mensagemDoVoucher(500, undefined)).toBe("Não foi possível concluir. Tente de novo.");
  });
});
