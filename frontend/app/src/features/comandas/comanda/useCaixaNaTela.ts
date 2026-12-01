import { useEffect, useRef, useState } from "react";

/**
 * What a box opened inside the comanda does without being a window: it takes the focus, Escape closes it and nothing else (the comanda window around it stays) and, once it is gone, the focus goes back
 * to whoever opened it, unless something else already took it.
 */
export function useCaixaNaTela<T extends HTMLElement>(onEscape: () => void, primeiro: string) {
  const caixa = useRef<T>(null);
  // Read while rendering the opening: the effect below already moves the focus inside.
  const [abriu] = useState(() => document.activeElement);
  const sair = useRef(onEscape);
  sair.current = onEscape;

  useEffect(() => {
    caixa.current?.querySelector<HTMLElement>(primeiro)?.focus();
    // The whole box, not only the field that took the focus.
    caixa.current?.scrollIntoView?.({ block: "nearest" });
    const tecla = (evento: KeyboardEvent) => {
      if (evento.key === "Escape" && caixa.current?.contains(evento.target as Node)) {
        // Capture on the window: the dialog around the box never sees the key.
        evento.preventDefault();
        evento.stopPropagation();
        sair.current();
      }
    };
    window.addEventListener("keydown", tecla, true);
    return () => {
      window.removeEventListener("keydown", tecla, true);
      // After the box left the page (a window around it may have taken the focus itself meanwhile).
      window.setTimeout(() => {
        const agora = document.activeElement;
        if (abriu instanceof HTMLElement && (!agora || agora === document.body || agora.matches('[role="dialog"]'))) {
          abriu.focus();
        }
      });
    };
  }, [abriu, primeiro]);

  return caixa;
}
