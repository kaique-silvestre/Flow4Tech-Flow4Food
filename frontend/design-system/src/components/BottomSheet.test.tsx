import { join } from "node:path";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useRef, useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { CORTE_TABLET } from "../faixa";
import { folha } from "../test-utils";
import { BottomSheet, SheetBody } from "./BottomSheet";
import { Button } from "./Button";
import { Menu } from "./Menu";
import { Tab, TabList, TabPanel, Tabs } from "./Tabs";

describe("BottomSheet", () => {
  it("is a labelled dialog with title, description, content and footer", () => {
    render(
      <BottomSheet
        open
        onOpenChange={() => undefined}
        title="Enviar rodada"
        description="Vai para a cozinha. Dá para desfazer por 8 segundos."
        footer={<Button>Enviar agora</Button>}
      >
        <p>3 itens</p>
      </BottomSheet>,
    );

    const dialog = screen.getByRole("dialog", { name: "Enviar rodada" });
    expect(dialog).toHaveAccessibleDescription("Vai para a cozinha. Dá para desfazer por 8 segundos.");
    expect(screen.getByText("3 itens")).toBeVisible();
    expect(screen.getByRole("button", { name: "Enviar agora" })).toBeVisible();
  });

  it("brings a failure into view, and marks a short confirmation as a dialog", () => {
    const rolar = vi.fn();
    Element.prototype.scrollIntoView = rolar;
    const folha = (error?: string) => (
      <BottomSheet open onOpenChange={() => undefined} title="Anonimizar" dialogo error={error} />
    );
    const { rerender } = render(folha());
    expect(screen.getByRole("dialog")).toHaveAttribute("data-dialogo", "true");
    expect(rolar).not.toHaveBeenCalled();

    rerender(folha("Falta o consentimento."));

    expect(rolar).toHaveBeenCalledWith({ block: "center" });
    expect(rolar.mock.contexts[0]).toBe(screen.getByRole("alert"));
    Reflect.deleteProperty(Element.prototype, "scrollIntoView");
  });

  it("renders nothing when closed", () => {
    render(<BottomSheet open={false} onOpenChange={() => undefined} title="Fechar conta" />);

    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("asks to close with Escape and keeps focus inside the sheet", async () => {
    const onOpenChange = vi.fn();
    render(
      <BottomSheet open onOpenChange={onOpenChange} title="Nova comanda" footer={<Button>OK</Button>}>
        <button type="button">Dar um nome</button>
      </BottomSheet>,
    );

    await userEvent.tab();
    expect(screen.getByRole("dialog")).toContainElement(document.activeElement as HTMLElement);
    await userEvent.keyboard("{Escape}");

    expect(onOpenChange).toHaveBeenCalledWith(false);
  });

  it("shows a failed request inline without closing, and announces busy while loading", () => {
    const { rerender } = render(
      <BottomSheet open onOpenChange={() => undefined} title="Fechar conta" error="Sem conexão. Tente de novo." />,
    );
    expect(screen.getByRole("alert")).toHaveTextContent("Sem conexão. Tente de novo.");
    expect(screen.getByRole("dialog")).toBeVisible();

    rerender(<BottomSheet open onOpenChange={() => undefined} title="Fechar conta" loading />);
    expect(screen.getByRole("dialog")).toHaveAttribute("aria-busy", "true");
  });
});

describe("BottomSheet shape", () => {
  it("draws where it sits, and asks for a window size or the quick window only when told", () => {
    const { rerender } = render(
      <BottomSheet open onOpenChange={() => undefined} title="Nova comanda" trail={["Comandas", "Nova comanda"]} />,
    );
    const folhaAberta = screen.getByRole("dialog");
    expect(folhaAberta.querySelector(".f4-sheet-trail")).toHaveTextContent("Comandas › Nova comanda");
    expect(folhaAberta).not.toHaveAttribute("data-size");
    expect(folhaAberta).not.toHaveAttribute("data-janela");
    expect(folhaAberta.querySelector(".f4-sheet-head")).toBeNull();

    rerender(<BottomSheet open onOpenChange={() => undefined} title="Nova comanda" size="xl" janela trail={[]} />);

    expect(screen.getByRole("dialog")).toHaveAttribute("data-size", "xl");
    expect(screen.getByRole("dialog")).toHaveAttribute("data-janela", "true");
    expect(screen.getByRole("dialog").querySelector(".f4-sheet-trail")).toBeNull();
  });

  it("builds a record: header with what comes before and after the title, tabs, a body and the footer; Fechar closes", async () => {
    const onOpenChange = vi.fn();
    render(
      <BottomSheet
        open
        onOpenChange={onOpenChange}
        title="Dona Maria"
        description="Cliente desde 2025"
        size="ficha"
        headerStart={<span>DM</span>}
        headerEnd={<Button size="sm">Redefinir acesso</Button>}
        closeButton
        footer={<Button>Salvar</Button>}
      >
        <Tabs defaultValue="a" className="f4-sheet-tabs">
          <TabList aria-label="Partes">
            <Tab value="a">Cadastro</Tab>
          </TabList>
          <SheetBody>
            <TabPanel value="a">Nome</TabPanel>
          </SheetBody>
        </Tabs>
      </BottomSheet>,
    );

    const ficha = screen.getByRole("dialog", { name: "Dona Maria" });
    expect(ficha).toHaveAccessibleDescription("Cliente desde 2025");
    const cabecalho = ficha.querySelector<HTMLElement>(".f4-sheet-head");
    expect(cabecalho).toHaveTextContent(/DM.*Dona Maria.*Redefinir acesso.*Fechar/);
    expect(ficha.querySelector(".f4-sheet-body")).toHaveTextContent("Nome");

    await userEvent.click(within(ficha).getByRole("button", { name: "Fechar" }));

    expect(onOpenChange).toHaveBeenCalledWith(false);
  });

  it("lets the header of a record wrap, so the title column keeps a floor beside any number of actions", () => {
    const css = folha(join(import.meta.dirname, "..", "styles.css"));

    expect(css).toMatch(/\n\.f4-sheet-head \{[^}]*flex-wrap: wrap;/);
    expect(css).toMatch(/\n\.f4-sheet-heading \{\s*flex: 1 1 12rem;\s*min-width: 0;/);
    expect(css).toMatch(/\n\.f4-sheet-actions \{[^}]*margin-left: auto;/);
  });

  it("keeps the header flat while only one side of it is used", () => {
    render(<BottomSheet open onOpenChange={() => undefined} title="Produto" closeButton />);

    expect(screen.getByRole("button", { name: "Fechar" })).toBeVisible();
  });

  it("lets Escape close an open menu before the sheet, and keeps the menu inside the window", async () => {
    const onOpenChange = vi.fn();
    render(
      <BottomSheet open onOpenChange={onOpenChange} title="Comanda">
        <Menu label="Mais ações" items={[{ label: "Renomear", onSelect: () => undefined }]} />
      </BottomSheet>,
    );
    await userEvent.click(screen.getByRole("button", { name: "Mais ações" }));
    expect(screen.getByRole("dialog")).toContainElement(screen.getByRole("menu"));

    await userEvent.keyboard("{Escape}");

    expect(screen.queryByRole("menu")).toBeNull();
    expect(onOpenChange).not.toHaveBeenCalled();
    expect(screen.getByRole("button", { name: "Mais ações" })).toHaveFocus();
    await userEvent.keyboard("{Escape}");
    expect(onOpenChange).toHaveBeenCalledWith(false);
  });

  it("is a bottom sheet on the phone and, from the tablet cut, a centered window in five sizes, never a side panel", () => {
    const css = folha(join(import.meta.dirname, "..", "styles.css"));
    const inicio = css.indexOf(`@media (min-width: ${CORTE_TABLET}px) {\n  .f4-sheet {`);
    expect(inicio).toBeGreaterThan(-1);
    const web = css.slice(inicio, css.indexOf("\n}", inicio));

    expect(css.slice(0, inicio)).toMatch(/\.f4-sheet::before \{[^}]*width: 36px/s);
    expect(web).toMatch(/inset: 0;[^}]*width: min\(440px[^}]*height: fit-content;[^}]*margin: auto/s);
    for (const [tamanho, largura] of [
      ["md", 600],
      ["lg", 760],
      ["xl", 1040],
    ] as const) {
      expect(web).toMatch(new RegExp(`data-size="${tamanho}"\\] \\{\\s*width: min\\(${largura}px`));
    }
    expect(web).toMatch(/data-size="ficha"\] \{[^}]*width: min\(820px[^}]*height: min\(760px/s);
    expect(web).toMatch(/data-janela\] \{[^}]*inset: 13vh 0 auto;[^}]*width: min\(540px/s);
    expect(web).not.toMatch(/left: auto|width: 420px/);
  });
});

/** The callers keep the open state themselves (no Radix trigger): these harnesses do what the screens do. */
function ComBotao({ montada = false }: { montada?: boolean }) {
  const [aberta, setAberta] = useState(false);
  const folha = (
    <BottomSheet
      open={aberta}
      onOpenChange={setAberta}
      title="Estornar"
      footer={<Button onClick={() => setAberta(false)}>Voltar</Button>}
    />
  );
  return (
    <>
      <button type="button" onClick={() => setAberta(true)}>
        Abrir estorno
      </button>
      {montada && !aberta ? null : folha}
    </>
  );
}

/** A menu sheet whose option closes it and opens the next one in the same step. */
function MenuQueTrocaDeFolha() {
  const [folha, setFolha] = useState<"menu" | "renomear" | null>(null);
  return (
    <>
      <button type="button" onClick={() => setFolha("menu")}>
        Mais
      </button>
      {folha === "menu" ? (
        <BottomSheet open onOpenChange={() => setFolha(null)} title="Ações">
          <button type="button" onClick={() => setFolha("renomear")}>
            Renomear
          </button>
        </BottomSheet>
      ) : null}
      {folha === "renomear" ? (
        <BottomSheet open onOpenChange={() => setFolha(null)} title="Renomear comanda">
          {/* biome-ignore lint/a11y/noAutofocus: the case under test, a field that takes the focus as the sheet opens. */}
          <input aria-label="Nome" autoFocus />
        </BottomSheet>
      ) : null}
    </>
  );
}

/** A confirmation over an open sheet; confirming can remove the button that asked. */
function FichaComConfirmacao() {
  const [ficha, setFicha] = useState(false);
  const [pedindo, setPedindo] = useState(false);
  const [feito, setFeito] = useState(false);
  return (
    <>
      <button type="button" onClick={() => setFicha(true)}>
        Abrir ficha
      </button>
      <BottomSheet open={ficha} onOpenChange={setFicha} title="Dona Maria">
        {feito ? null : (
          <button type="button" onClick={() => setPedindo(true)}>
            Anonimizar cliente
          </button>
        )}
        {pedindo ? (
          <BottomSheet
            open
            dialogo
            onOpenChange={() => setPedindo(false)}
            title="Anonimizar"
            footer={
              <>
                <Button onClick={() => setPedindo(false)}>Voltar</Button>
                <Button
                  onClick={() => {
                    setFeito(true);
                    setPedindo(false);
                  }}
                >
                  Confirmar
                </Button>
              </>
            }
          />
        ) : null}
      </BottomSheet>
    </>
  );
}

/** A caller that sends the focus somewhere else when the sheet closes. */
function ComDestino() {
  const [aberta, setAberta] = useState(false);
  const destino = useRef<HTMLInputElement>(null);
  return (
    <>
      <button type="button" onClick={() => setAberta(true)}>
        Buscar
      </button>
      <input aria-label="Busca" ref={destino} />
      <BottomSheet
        open={aberta}
        onOpenChange={() => {
          setAberta(false);
          setTimeout(() => destino.current?.focus());
        }}
        title="Opções"
      />
    </>
  );
}

describe("BottomSheet focus return", () => {
  const fechada = () => waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());

  it("gives the focus back to the control that opened it, on Escape", async () => {
    render(<ComBotao />);
    const abrir = screen.getByRole("button", { name: "Abrir estorno" });

    await userEvent.click(abrir);
    await userEvent.keyboard("{Escape}");

    await fechada();
    await waitFor(() => expect(abrir).toHaveFocus());
  });

  it("does the same for a sheet that is only mounted while open, closed by its own button", async () => {
    render(<ComBotao montada />);
    const abrir = screen.getByRole("button", { name: "Abrir estorno" });

    await userEvent.click(abrir);
    await userEvent.click(screen.getByRole("button", { name: "Voltar" }));

    await fechada();
    await waitFor(() => expect(abrir).toHaveFocus());
  });

  it("returns to the control that started the chain when one sheet replaced another, even with an autofocus field", async () => {
    render(<MenuQueTrocaDeFolha />);
    const mais = screen.getByRole("button", { name: "Mais" });

    await userEvent.click(mais);
    await userEvent.click(screen.getByRole("button", { name: "Renomear" }));
    const campo = screen.getByRole("textbox", { name: "Nome" });
    // The menu finishes closing after the next sheet is up: it must not take the focus from it.
    await new Promise((pronto) => setTimeout(pronto, 20));
    expect(campo).toHaveFocus();
    await userEvent.keyboard("{Escape}");

    await fechada();
    await waitFor(() => expect(mais).toHaveFocus());
  });

  it("returns to the button inside the sheet below, and stays in that sheet when the button is gone", async () => {
    render(<FichaComConfirmacao />);
    const abrir = screen.getByRole("button", { name: "Abrir ficha" });
    await userEvent.click(abrir);

    await userEvent.click(screen.getByRole("button", { name: "Anonimizar cliente" }));
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(screen.getByRole("button", { name: "Anonimizar cliente" })).toHaveFocus());

    await userEvent.click(screen.getByRole("button", { name: "Anonimizar cliente" }));
    await userEvent.click(
      within(screen.getByRole("dialog", { name: "Anonimizar" })).getByRole("button", { name: "Confirmar" }),
    );
    const ficha = await screen.findByRole("dialog", { name: "Dona Maria" });
    await new Promise((pronto) => setTimeout(pronto, 20));
    expect(ficha).toContainElement(document.activeElement as HTMLElement);

    await userEvent.keyboard("{Escape}");
    await fechada();
    await waitFor(() => expect(abrir).toHaveFocus());
  });

  it("leaves the focus where the caller put it while closing", async () => {
    render(<ComDestino />);

    await userEvent.click(screen.getByRole("button", { name: "Buscar" }));
    await userEvent.keyboard("{Escape}");
    await fechada();
    await new Promise((pronto) => setTimeout(pronto, 20));

    expect(screen.getByRole("textbox", { name: "Busca" })).toHaveFocus();
  });
});
