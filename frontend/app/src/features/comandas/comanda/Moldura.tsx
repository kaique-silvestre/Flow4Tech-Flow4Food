import { BottomSheet, Button, type Faixa, Kbd } from "@flow4tech/design-system";
import { type ReactNode, useEffect, useRef } from "react";
import { BarraDeFila } from "../../fila/BarraDeFila";

/** "Fechar": back to the list. The Esc hint is drawn only where the key works (the computer window). */
export function BotaoFechar({
  onClick,
  comEsc,
  disabled = false,
}: {
  onClick: () => void;
  comEsc: boolean;
  disabled?: boolean;
}) {
  return (
    <Button variant="secondary" size="sm" className="comanda-fechar-janela" disabled={disabled} onClick={onClick}>
      Fechar
      {comEsc ? <Kbd aria-hidden="true">Esc</Kbd> : null}
    </Button>
  );
}

interface Props {
  faixa: Faixa;
  /** A round is staged and not sent: closing by accident would lose it. */
  pendente: boolean;
  onFechar: () => void;
  /** What is drawn has no header of its own (loading, a failure, the receipt): the frame offers the way out. */
  solta?: boolean;
  children: ReactNode;
}

/**
 * Where the open comanda lives (ADR-022): the whole screen on the phone, the 420 px panel over the list on the tablet and the 1120x780 window over the list on the computer.
 * Reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&open=3.
 */
export function Moldura({ faixa, pendente, onFechar, solta = false, children }: Props) {
  if (faixa === "celular") {
    return <>{children}</>;
  }

  const conteudo = (
    <>
      {solta ? (
        <div className="comanda-estado-topo">
          <BotaoFechar onClick={onFechar} comEsc={faixa === "computador"} />
        </div>
      ) : null}
      {solta ? <div className="comanda-estado">{children}</div> : children}
    </>
  );
  return faixa === "tablet" ? (
    <section className="dividido-painel" aria-label="Comanda aberta">
      {conteudo}
    </section>
  ) : (
    <Janela pendente={pendente} onFechar={onFechar}>
      {conteudo}
    </Janela>
  );
}

/**
 * The computer window. Escape closes it, except while a field holds text or an unsent round exists (the field keeps the key, as before there was a window); a click outside closes it only with
 * nothing staged. "Fechar" always closes.
 */
function Janela({ pendente, onFechar, children }: { pendente: boolean; onFechar: () => void; children: ReactNode }) {
  const porTecla = useRef(false);
  useEffect(() => {
    const tecla = () => {
      porTecla.current = true;
    };
    const ponteiro = () => {
      porTecla.current = false;
    };
    // Capture on the window: it runs before the dialog decides to close.
    window.addEventListener("keydown", tecla, true);
    window.addEventListener("pointerdown", ponteiro, true);
    return () => {
      window.removeEventListener("keydown", tecla, true);
      window.removeEventListener("pointerdown", ponteiro, true);
    };
  }, []);

  function pedirParaFechar() {
    const campo = document.activeElement instanceof HTMLInputElement ? document.activeElement : null;
    const segurar = porTecla.current ? campo !== null && (campo.value !== "" || pendente) : pendente;
    if (!segurar) {
      onFechar();
    }
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => {
        if (!aberta) {
          pedirParaFechar();
        }
      }}
      title="Comanda aberta"
      size="xl"
    >
      <section className="comanda-janela" aria-label="Comanda aberta">
        {/* The window covers the banner of the shell: what it says, and the queue it opens, stay reachable here without closing (which would drop a staged round). */}
        <BarraDeFila naJanela />
        {children}
      </section>
    </BottomSheet>
  );
}
