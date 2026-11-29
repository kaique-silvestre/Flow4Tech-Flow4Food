import * as Dialog from "@radix-ui/react-dialog";
import { type ReactNode, useCallback, useEffect, useRef, useState } from "react";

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
  /** On the computer: a centered window (prototype `.qp`) instead of the side panel. The phone and the tablet ignore it. */
  janela?: boolean;
  /** A short confirmation: a small dialog on the tablet and the computer, the bottom sheet on the phone. */
  dialogo?: boolean;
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

/** Short tasks over the list (new comanda, send the round, close the bill). Radix Dialog gives the focus trap, Escape and the labelled dialog role. */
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
          aria-busy={loading || undefined}
          data-janela={janela || undefined}
          data-dialogo={dialogo || undefined}
          {...(description ? {} : { "aria-describedby": undefined })}
        >
          <Dialog.Title className="f4-sheet-title">{title}</Dialog.Title>
          {description ? <Dialog.Description className="f4-sheet-desc">{description}</Dialog.Description> : null}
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
