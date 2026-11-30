import { PageHeader, type PageHeaderProps } from "@flow4tech/design-system";
import { createContext, useCallback, useContext, useLayoutEffect, useMemo, useState } from "react";
import { createPortal } from "react-dom";

/** The place the shell keeps for the header of the screen: above the offline notice on every band (the sub line of the phone sits beside it). */
interface AlvoDoTitulo {
  no: HTMLElement | null;
  /** A screen draws its own header there while the returned release has not been called. */
  ocupar: () => () => void;
}

export const AlvoDoTituloContext = createContext<AlvoDoTitulo | null>(null);

/** The shell's side: the place to hand to the screens, and whether one of them filled it (when none did, the shell writes the title of the route). */
export function useAlvoDoTitulo() {
  const [no, definirNo] = useState<HTMLElement | null>(null);
  const [quantos, definirQuantos] = useState(0);
  const ocupar = useCallback(() => {
    definirQuantos((n) => n + 1);
    return () => definirQuantos((n) => n - 1);
  }, []);
  const alvo = useMemo(() => ({ no, ocupar }), [no, ocupar]);
  return { alvo, definirNo, ocupado: quantos > 0 };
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

  return alvo.no ? createPortal(cabecalho, alvo.no) : null;
}
