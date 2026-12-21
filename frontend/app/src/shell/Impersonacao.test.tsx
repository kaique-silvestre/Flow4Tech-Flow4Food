import { act, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { entrarComCodigo, lerSessao, reiniciarSessaoParaTestes } from "../features/sessao/sessao";
import { json, sessaoJson, stubRede } from "../test-utils";
import { entrarSeHouverCodigo, tempoRestante, tirarCodigoDoEndereco } from "./entradaDaImpersonacao";
import { FaixaDeImpersonacao } from "./Impersonacao";

const faixa = (fimEm: string, modo = "leitura") => ({
  id: "0197e2e0-0000-7000-8000-0000000000f1",
  administradorNome: "Bia Nogueira",
  organizacaoNome: "Cantina do Zé",
  usuarioNome: "Lia",
  modo,
  fimEm,
});

beforeEach(() => {
  reiniciarSessaoParaTestes();
  window.history.replaceState(null, "", "/");
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.useRealTimers();
});

describe("o endereco da entrada", () => {
  it("takes the code out of the fragment at once, so it never stays in the history", () => {
    window.history.replaceState(null, "", "/salao?x=1#imp=i1.abc.def");
    expect(tirarCodigoDoEndereco()).toBe("i1.abc.def");
    expect(window.location.hash).toBe("");
    expect(window.location.pathname + window.location.search).toBe("/salao?x=1");
  });

  it("does nothing without a code", () => {
    window.history.replaceState(null, "", "/#outro");
    expect(tirarCodigoDoEndereco()).toBeNull();
    expect(window.location.hash).toBe("#outro");
  });

  it("posts the code in the body with the CSRF header and starts the session with the strip data", async () => {
    window.history.replaceState(null, "", "/#imp=i1.abc.def");
    const chamadas = stubRede({
      "POST /impersonacao/entrar": json({ ...sessaoJson(), impersonacao: faixa("2099-01-01T00:00:00Z") }),
    });
    expect(await entrarSeHouverCodigo()).toBe("ok");
    expect(chamadas[0]?.body).toEqual({ codigo: "i1.abc.def" });
    expect(chamadas[0]?.headers.get("X-F4T-Csrf")).toBe("1");
    expect(chamadas[0]?.path).not.toContain("i1.abc");
    expect(lerSessao()).toMatchObject({ status: "ativa", impersonacao: { usuarioNome: "Lia", modo: "leitura" } });
  });

  it.each([
    [401, "invalida"],
    [409, "desligada"],
    [500, "erro"],
  ])("maps a %i answer of the exchange to %s and leaves the device anonymous", async (status, esperado) => {
    stubRede({ "POST /impersonacao/entrar": new Response(null, { status }) });
    expect(await entrarComCodigo("i1.x.y")).toBe(esperado);
    expect(lerSessao().status).not.toBe("ativa");
  });
});

describe("tempo restante", () => {
  it("counts down in mm:ss and h:mm:ss and never goes negative", () => {
    const base = Date.parse("2026-12-20T12:00:00Z");
    expect(tempoRestante("2026-12-20T12:14:05Z", base)).toBe("14:05");
    expect(tempoRestante("2026-12-20T13:01:01Z", base)).toBe("1:01:01");
    expect(tempoRestante("2026-12-20T11:00:00Z", base)).toBe("00:00");
  });
});

describe("a faixa fixa", () => {
  async function entrarComFaixa(fimEm: string, modo = "leitura") {
    const chamadas = stubRede({
      "POST /impersonacao/entrar": json({ ...sessaoJson(), impersonacao: faixa(fimEm, modo) }),
      "POST /impersonacao/encerrar": new Response(null, { status: 204 }),
    });
    await entrarComCodigo("i1.abc.def");
    return chamadas;
  }

  it("says who is inside, where, as whom, the mode and the time left", async () => {
    await entrarComFaixa(new Date(Date.now() + 14 * 60_000 + 30_000).toISOString());
    render(<FaixaDeImpersonacao />);
    const estado = screen.getByRole("status");
    expect(estado).toHaveTextContent("Bia Nogueira está em Cantina do Zé como Lia");
    expect(estado).toHaveTextContent("somente leitura");
    expect(estado).toHaveTextContent(/Restam 14:[23]\d/);
  });

  it("is absent for a person signed in with their own password", async () => {
    stubRede({ "POST /impersonacao/entrar": json(sessaoJson()) });
    await entrarComCodigo("i1.abc.def");
    render(<FaixaDeImpersonacao />);
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
  });

  it("ends the impersonation on the server and leaves the device anonymous", async () => {
    const chamadas = await entrarComFaixa(new Date(Date.now() + 600_000).toISOString(), "escrita");
    render(<FaixaDeImpersonacao />);
    expect(screen.getByRole("status")).toHaveTextContent("leitura e escrita");
    await userEvent.setup().click(screen.getByRole("button", { name: "Encerrar" }));
    expect(chamadas.some((c) => c.path === "/impersonacao/encerrar" && c.method === "POST")).toBe(true);
    expect(lerSessao().status).toBe("anonima");
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
  });

  it("warns when the clock reaches zero", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    await entrarComFaixa(new Date(Date.now() + 2000).toISOString());
    render(<FaixaDeImpersonacao />);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(3000);
    });
    expect(screen.getByRole("status")).toHaveTextContent("A sessão acabou");
  });
});
