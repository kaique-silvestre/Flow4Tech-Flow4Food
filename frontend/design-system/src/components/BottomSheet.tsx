import * as Dialog from "@radix-ui/react-dialog";
import { type ReactNode, useCallback, useEffect, useRef, useState } from "react";
import { Button } from "./Button";
import { Kbd } from "./Kbd";

export interface BottomSheetProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  /** One sentence under the title (where the action goes, what can be undone). */
  description?: string | undefined;
  children?: ReactNode;
  /** Buttons at the bottom; the primary one goes last. */
  footer?: ReactNode;
  /** A failed request: inline message with the sheet kept open so nothing is lost. */
  error?: string | undefined;
  /** A request is in flight: the sheet announces it as busy. */
  loading?: boolean;
  /** From 500px: the quick window near the top of the screen (prototype `.qp`, 540px). The phone ignores it. */
  janela?: boolean;
  /** A short confirmation (the smallest window, which is the default). */
  dialogo?: boolean;
  /** Width of the window from 500px: 440 (default), 600, 760 or 1040px; `ficha` is the record, 820x760 with a header, tabs, a scrolling `SheetBody` and the footer as its save bar. The phone ignores it. */
  size?: "sm" | "md" | "lg" | "xl" | "ficha";
  /** Where the sheet sits ("Comandas", "Nova comanda"); drawn on the phone only. */
  trail?: readonly string[] | undefined;
  /** Before the title (the avatar of a record). */
  headerStart?: ReactNode;
  /** After the title: the actions of a record. */
  headerEnd?: ReactNode;
  /** A "Fechar" button with its Esc hint at the end of the header. */
  closeButton?: boolean;
}

/** For each sheet on screen: the control that opened it, then whoever opened the sheet that control was in. */
const cadeias = new WeakMap<Element, HTMLElement[]>();

function quemAbriu(): HTMLElement[] {
  const ativo = document.activeElement as HTMLElement | null;
  const folha = ativo?.closest(".f4-sheet");
  return ativo ? [ativo, ...((folha && cadeias.get(folha)) || [])] : [];
}

/**
 * The first of the openers that can still take the focus, never one behind a sheet that stays open. Nothing happens when
 * something else already holds the focus (the sheet that replaced this one, or a field the caller chose).
 */
function devolverFoco(cadeia: HTMLElement[]) {
  if (document.activeElement && document.activeElement !== document.body) {
    return;
  }

  const topo = [...document.querySelectorAll<HTMLElement>('.f4-sheet[data-state="open"]')].pop();
  for (const alvo of cadeia) {
    if (alvo.isConnected && (!topo || topo.contains(alvo))) {
      alvo.focus();
      // A disabled control ignores the call: try the one before it.
      if (document.activeElement === alvo) {
        return;
      }
    }
  }

  topo?.focus();
}

/** Short tasks over the list (new comanda, send the round, close the bill): a bottom sheet on the phone, a centered window from 500px. Radix Dialog gives the focus trap, Escape and the labelled dialog role. */
export function BottomSheet({
  open,
  onOpenChange,
  title,
  description,
  children,
  footer,
  error,
  loading = false,
  janela = false,
  dialogo = false,
  size = "sm",
  trail,
  headerStart,
  headerEnd,
  closeButton = false,
}: BottomSheetProps) {
  const falha = useRef<HTMLParagraphElement>(null);
  // The callers hold the open state (no Radix trigger), so the sheet remembers who opened it. Read while rendering the
  // opening: after the commit an autoFocus field inside the sheet already holds the focus.
  const [abertura, setAbertura] = useState({ open: false, cadeia: [] as HTMLElement[] });
  if (abertura.open !== open) {
    setAbertura({ open, cadeia: open ? quemAbriu() : abertura.cadeia });
  }
  const { cadeia } = abertura;
  // Stable while the sheet is open: Radix composes this ref with its own.
  const registrar = useCallback(
    (folha: HTMLDivElement | null) => {
      if (folha) {
        cadeias.set(folha, cadeia);
      }
    },
    [cadeia],
  );
  // The message sits after the content: on a short screen the pinned footer would hide it. Centered, so it clears the footer.
  useEffect(() => {
    if (error) {
      falha.current?.scrollIntoView?.({ block: "center" });
    }
  }, [error]);
  const comCabecalho = size === "ficha" || headerStart || headerEnd || closeButton;
  const titulo = (
    <>
      <Dialog.Title className="f4-sheet-title">{title}</Dialog.Title>
      {description ? <Dialog.Description className="f4-sheet-desc">{description}</Dialog.Description> : null}
    </>
  );
  return (
    <Dialog.Root open={open} onOpenChange={onOpenChange}>
      <Dialog.Portal>
        <Dialog.Overlay className="f4-scrim" />
        <Dialog.Content
          ref={registrar}
          className="f4-sheet"
          onCloseAutoFocus={(event) => {
            event.preventDefault();
            devolverFoco(cadeia);
          }}
          // Escape inside an open menu closes the menu only.
          onEscapeKeyDown={(event) => {
            if ((event.target as Element).closest?.('[role="menu"]')) {
              event.preventDefault();
            }
          }}
          aria-busy={loading || undefined}
          data-size={size === "sm" ? undefined : size}
          data-janela={janela || undefined}
          data-dialogo={dialogo || undefined}
          {...(description ? {} : { "aria-describedby": undefined })}
        >
          {trail && trail.length > 0 ? (
            <p className="f4-sheet-trail">
              {trail.slice(0, -1).map((parte) => `${parte} › `)}
              <span>{trail.at(-1)}</span>
            </p>
          ) : null}
          {comCabecalho ? (
            <div className="f4-sheet-head">
              {headerStart}
              <div className="f4-sheet-heading">{titulo}</div>
              {headerEnd || closeButton ? (
                <div className="f4-sheet-actions">
                  {headerEnd}
                  {closeButton ? (
                    <Dialog.Close asChild>
                      <Button variant="secondary" size="sm">
                        Fechar <Kbd aria-hidden="true">Esc</Kbd>
                      </Button>
                    </Dialog.Close>
                  ) : null}
                </div>
              ) : null}
            </div>
          ) : (
            titulo
          )}
          {children}
          {error ? (
            <p ref={falha} role="alert" className="f4-field-error">
              {error}
            </p>
          ) : null}
          {footer ? <div className="f4-sheet-footer">{footer}</div> : null}
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}

/** The scrolling body of a record (`size="ficha"`): put the tab panels in it, under a `TabList` inside `<Tabs className="f4-sheet-tabs">`. */
export function SheetBody({ children }: { children: ReactNode }) {
  return <div className="f4-sheet-body">{children}</div>;
}
