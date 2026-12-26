import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const impressora = (id: string, nome: string, extra: Record<string, unknown> = {}) => ({
  id,
  nome,
  largura: 80,
  ativa: true,
  pracaIds: [] as string[],
  conectada: false,
  ultimaImpressaoEm: null,
  ...extra,
});
const PRACAS = [
  { id: "cozinha", nome: "Cozinha", ordem: 1 },
  { id: "bar", nome: "Bar", ordem: 2 },
];
const base = (permissoes: string[], extra: Record<string, unknown> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /cozinha/impressoras": jsonDoContrato("get", "/cozinha/impressoras", 200, {
    impressoras: [
      impressora("i1", "Impressora do bar", { pracaIds: ["bar"], conectada: true }),
      impressora("i2", "Antiga", { ativa: false, largura: 58 }),
    ],
    pracas: PRACAS,
  }),
  "GET /cozinha/impressao": jsonDoContrato("get", "/cozinha/impressao", 200, {
    modo: "automatica",
    impressoras: [],
    falhas: [],
    pracasSemImpressora: ["Cozinha"],
  }),
  ...extra,
});

describe("impressoras da cozinha", () => {
  it("who only manages printers sees them, their state and the station nobody prints for", async () => {
    stubRede(base(["comanda:ver", "cozinha:ver-fila", "impressora:gerenciar"]) as never);
    await renderEm("/gestao/cozinha-e-bar");

    const lista = await screen.findByRole("list", { name: "Impressoras" });
    const [doBar, antiga] = within(lista).getAllByRole("listitem") as [HTMLElement, HTMLElement];
    expect(within(doBar).getByText("Papel de 80 mm · Bar")).toBeVisible();
    expect(within(doBar).getByText("Conectada")).toBeVisible();
    expect(within(antiga).getByText("Papel de 58 mm · Todas as praças")).toBeVisible();
    expect(within(antiga).getByText("Desligada")).toBeVisible();
    expect(await screen.findByText(/Sem impressora: Cozinha/)).toBeVisible();
    expect(screen.getByRole("link", { name: "Abrir a estação de impressão" })).toHaveAttribute(
      "href",
      "/gestao/cozinha/estacao",
    );
    expect(screen.queryByRole("heading", { name: "Praças" })).toBeNull();
  });

  it("creates a printer for chosen stations and says in words why it could not", async () => {
    let vezes = 0;
    const chamadas = stubRede(
      base(["comanda:ver", "impressora:gerenciar"], {
        "POST /cozinha/impressoras": () => {
          vezes += 1;
          return vezes === 1
            ? json({ codigo: "em-uso" }, { status: 409 })
            : json(impressora("i3", "Forno"), { status: 201 });
        },
      }) as never,
    );
    await renderEm("/gestao/cozinha-e-bar");

    await userEvent.click(await screen.findByRole("button", { name: "Nova impressora" }));
    await userEvent.click(screen.getByRole("switch", { name: "Todas as praças" }));
    await userEvent.click(screen.getByRole("button", { name: "Criar" }));
    expect(screen.getByText("Dê um nome à impressora.")).toBeVisible();
    expect(screen.getByText(/Escolha ao menos uma praça/)).toBeVisible();

    await userEvent.type(screen.getByRole("textbox", { name: "Nome" }), "Forno");
    await userEvent.click(screen.getByRole("radio", { name: "58 mm" }));
    await userEvent.click(screen.getByRole("checkbox", { name: "Cozinha" }));
    await userEvent.click(screen.getByRole("button", { name: "Criar" }));
    expect(await screen.findByText("Já existe uma impressora com este nome.")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Criar" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(chamadas.filter((c) => c.method === "POST" && c.path === "/cozinha/impressoras").at(-1)?.body).toEqual({
      nome: "Forno",
      largura: 58,
      pracaIds: ["cozinha"],
      ativa: true,
    });
  });
});
