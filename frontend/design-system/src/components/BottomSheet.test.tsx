import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useRef, useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { BottomSheet } from "./BottomSheet";
import { Button } from "./Button";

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
