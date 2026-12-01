import { describe, expect, it } from "vitest";
import {
  type CamposDoCliente,
  desde,
  formatarContato,
  iniciais,
  mensagemDeErro,
  paraEnvio,
  situacaoDoCliente,
  validarCliente,
} from "./logica";

const campos = (parte: Partial<CamposDoCliente> = {}): CamposDoCliente => ({
  nome: "Dona Maria",
  telefone: "",
  email: "",
  documento: "",
  ...parte,
});

describe("validarCliente (the rules of the server, worded before the request)", () => {
  it("accepts a name alone: every contact is optional", () => {
    expect(validarCliente(campos())).toEqual({});
  });

  it("requires a name and limits it to 120 characters", () => {
    expect(validarCliente(campos({ nome: "   " })).nome).toBe("Informe o nome.");
    expect(validarCliente(campos({ nome: "a".repeat(121) })).nome).toBe("Use no máximo 120 caracteres.");
    expect(validarCliente(campos({ nome: "a".repeat(120) }))).toEqual({});
  });

  it.each(["(31) 99812-4410", "31 3224-9080", "+55 31 99812-4410"])("accepts the phone %s", (telefone) => {
    expect(validarCliente(campos({ telefone }))).toEqual({});
  });

  it.each(["99812-4410", "123", "abc"])("refuses the phone %s", (telefone) => {
    expect(validarCliente(campos({ telefone })).telefone).toBe("Use DDD e número.");
  });

  it("checks the shape of the e-mail", () => {
    expect(validarCliente(campos({ email: "maria@email.com" }))).toEqual({});
    for (const email of ["maria", "maria@", "@email.com", "ma ria@email.com", "maria@email", "a@b@c.com"]) {
      expect(validarCliente(campos({ email })).email).toBe("E-mail inválido.");
    }
  });

  it("accepts a CPF (11 digits) or a CNPJ (14 digits) as document", () => {
    expect(validarCliente(campos({ documento: "412.870.690-15" }))).toEqual({});
    expect(validarCliente(campos({ documento: "28.771.304/0001-55" }))).toEqual({});
    expect(validarCliente(campos({ documento: "4128706901" })).documento).toBe("CPF tem 11 dígitos e CNPJ tem 14.");
  });
});

describe("paraEnvio", () => {
  it("trims the fields and sends a blank contact as null", () => {
    expect(paraEnvio(campos({ nome: "  Ana  ", telefone: " 31998124410 ", email: "  " }))).toEqual({
      nome: "Ana",
      telefone: "31998124410",
      email: null,
      documento: null,
    });
  });
});

describe("situacaoDoCliente", () => {
  const vigente = { estado: "ativo", consentimento: { concedido: true, revogadoEm: null } };

  it("names the three situations in words, each with its marker", () => {
    expect(situacaoDoCliente(vigente)).toEqual({ tom: "success", texto: "Ativo", vigente: true });
    expect(
      situacaoDoCliente({ ...vigente, consentimento: { concedido: true, revogadoEm: "2026-11-20T12:00:00Z" } }),
    ).toEqual({ tom: "warning", texto: "Consentimento retirado", vigente: false });
    expect(situacaoDoCliente({ ...vigente, estado: "anonimizado" })).toEqual({
      tom: "neutral",
      texto: "Anonimizado",
      vigente: false,
    });
  });
});

describe("iniciais", () => {
  it.each([
    ["Dona Maria", "DM"],
    ["Ana Beatriz Nogueira", "AB"],
    ["Bruno (balcão)", "B"],
    ["Tec Vale Ltda.", "TV"],
    ["  ", ""],
  ])("takes the first letters of %j", (nome, esperado) => {
    expect(iniciais(nome)).toBe(esperado);
  });
});

describe("desde", () => {
  it("writes the date of an instant as dd/mm/aaaa, and nothing for a missing one", () => {
    expect(desde("2026-11-20T12:00:00Z")).toBe("20/11/2026");
    expect(desde(null)).toBe("");
  });
});

describe("mensagemDeErro", () => {
  it.each([
    [403, undefined, "Você não tem permissão para isso."],
    [400, "consentimento-obrigatorio", "O cadastro só segue com o consentimento do cliente."],
    [400, "invalido", "Confira os dados: nome, telefone com DDD, e-mail e documento."],
    [404, "nao-encontrado", "Cliente não encontrado."],
    [409, "anonimizado", "Este cadastro foi anonimizado e não muda mais."],
    [409, "consentimento-revogado", "O cliente retirou o consentimento: o cadastro não muda mais."],
    [409, "consentimento-ja-revogado", "O consentimento já tinha sido retirado."],
    [409, "fiado-em-aberto", "Quite o fiado antes de anonimizar."],
    [409, "versao-desatualizada", "Esta comanda foi alterada. Confira e tente de novo."],
    [409, "comanda-nao-aberta", "A comanda não está mais aberta."],
    [404, "nao-encontrada", "Comanda não encontrada."],
    [404, "cliente-nao-encontrado", "Cliente não encontrado."],
    [409, "cliente-indisponivel", "Este cliente não pode ser vinculado: sem consentimento vigente."],
    [500, undefined, "Não foi possível concluir. Tente de novo."],
  ])("words %i %s", (status, codigo, texto) => {
    expect(mensagemDeErro(status, codigo)).toBe(texto);
  });
});

describe("how a contact is read", () => {
  it.each([
    ["telefone", "31998712204", "(31) 99871-2204"],
    ["telefone", "3132221000", "(31) 3222-1000"],
    ["telefone", "5531998712204", "+55 (31) 99871-2204"],
    ["documento", "41287069015", "412.870.690-15"],
    ["documento", "12345678000190", "12.345.678/0001-90"],
  ] as const)("formats %s %s", (tipo, valor, esperado) => {
    expect(formatarContato(tipo, valor)).toBe(esperado);
  });

  it.each([
    ["telefone", "***-**04"],
    ["documento", "***-**15"],
    ["telefone", "123"],
    ["documento", ""],
  ] as const)("leaves %s %j as it came", (tipo, valor) => {
    expect(formatarContato(tipo, valor)).toBe(valor);
  });

  it("keeps an absent contact absent", () => {
    expect(formatarContato("telefone", null)).toBeNull();
  });
});
