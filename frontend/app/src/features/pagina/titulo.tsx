import { PageHeader, type PageHeaderProps } from "@flow4tech/design-system";
import { createContext, useCallback, useContext, useLayoutEffect, useMemo, useState } from "react";
import { createPortal } from "react-dom";

/** The place the shell keeps for the header of the screen, above the offline notice on every band. */
interface AlvoDoTitulo {
  no: HTMLElement | null;
  /** Phone only: where the subtitle and the buttons go, after the unit line and the theme button, so the page is in the order it is read (and tabbed). */
  resto: HTMLElement | null;
  /** A screen draws its own header there while the returned release has not been called. */
  ocupar: () => () => void;
}

export const AlvoDoTituloContext = createContext<AlvoDoTitulo | null>(null);

/** The shell's side: the places to hand to the screens, and whether one of them filled them (when none did, the shell writes the title of the route). */
export function useAlvoDoTitulo() {
  const [no, definirNo] = useState<HTMLElement | null>(null);
  const [resto, definirResto] = useState<HTMLElement | null>(null);
  const [quantos, definirQuantos] = useState(0);
  const ocupar = useCallback(() => {
    definirQuantos((n) => n + 1);
    return () => definirQuantos((n) => n - 1);
  }, []);
  const alvo = useMemo(() => ({ no, resto, ocupar }), [no, resto, ocupar]);
  return { alvo, definirNo, definirResto, ocupado: quantos > 0 };
}

/**
 * The title of a screen whose words or buttons come from its data (the route names the rest). The screen declares it; the shell shows it in its header, so it is the one `h1` of the page.
 * `reservaDeFoco` makes it the place a window returns the focus to when the button that opened it is gone.
 */
export function TituloDaTela({ reservaDeFoco = false, ...props }: PageHeaderProps & { reservaDeFoco?: boolean }) {
  const alvo = useContext(AlvoDoTituloContext);
  const ocupar = alvo?.ocupar;
  useLayoutEffect(() => ocupar?.(), [ocupar]);
  // The focus goes to the title itself: the phone header takes the wrappers out of its layout (`display: contents`), and such a box cannot be focused.
  const cabecalho = <PageHeader {...props} focusFallback={reservaDeFoco} />;
  if (!alvo) {
    return cabecalho;
  }

  if (!alvo.no) {
    return null;
  }

  if (!alvo.resto) {
    return createPortal(cabecalho, alvo.no);
  }

  const { subtitle, actions, ...titulo } = props;
  return (
    <>
      {createPortal(<PageHeader {...titulo} focusFallback={reservaDeFoco} />, alvo.no)}
      {createPortal(
        // The classes of the page header, so the subtitle and the buttons look the same on both sides of the split.
        <div className="f4-page-header">
          {subtitle ? (
            <div className="f4-page-header-text">
              <p>{subtitle}</p>
            </div>
          ) : null}
          {actions ? <div className="f4-page-header-actions">{actions}</div> : null}
        </div>,
        alvo.resto,
      )}
    </>
  );
}
