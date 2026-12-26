import { useEffect, useRef } from "react";
import { usePreferencia } from "../comandas/web/preferencias";

/**
 * The screen of the wall: the board alone, over the whole window and in larger letters, remembered on this device. The browser only goes full screen by a touch, so after a reload the board still
 * covers the page and the touch is needed again only to hide the bars of the browser. Esc leaves both. `cabe`: false on the phone, which has no such mode.
 */
export function useMonitor(cabe: boolean) {
  const [guardado, definir] = usePreferencia("f4t-cozinha-monitor", (valor) => valor === true);
  const ligado = guardado && cabe;
  const ref = useRef<HTMLElement>(null);
  const sair = useRef(() => {});
  sair.current = () => definir(false);

  // What is behind cannot be seen, so it cannot take the focus either.
  useEffect(() => {
    if (!ligado) {
      return;
    }

    const escondidos: Element[] = [];
    for (let no: Element | null = ref.current; no && no !== document.body; no = no.parentElement) {
      escondidos.push(...[...(no.parentElement?.children ?? [])].filter((e) => e !== no && !e.hasAttribute("inert")));
    }

    for (const e of escondidos) {
      e.setAttribute("inert", "");
    }

    return () => {
      for (const e of escondidos) {
        e.removeAttribute("inert");
      }
    };
  }, [ligado]);

  useEffect(() => {
    const mudou = () => {
      if (!document.fullscreenElement) {
        sair.current();
      }
    };
    const tecla = (e: KeyboardEvent) => {
      if (e.key === "Escape" && !document.querySelector(".f4-sheet")) {
        sair.current();
      }
    };
    document.addEventListener("fullscreenchange", mudou);
    document.addEventListener("keydown", tecla);
    return () => {
      document.removeEventListener("fullscreenchange", mudou);
      document.removeEventListener("keydown", tecla);
      if (document.fullscreenElement) {
        void document.exitFullscreen();
      }
    };
  }, []);

  function alternar() {
    definir(!ligado);
    // A browser that refuses (or has no such thing, like the iPhone) still gets the larger board.
    void (ligado
      ? document.fullscreenElement && document.exitFullscreen()
      : document.documentElement.requestFullscreen?.().catch(() => undefined));
  }

  return { ref, ligado, alternar };
}
