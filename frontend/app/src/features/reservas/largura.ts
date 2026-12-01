import { useLayoutEffect, useState } from "react";

/** Whether the element given to `medir` is narrower than `limite` pixels. Not measured yet (or not laid out) reads as wide. */
export function useCaixaEstreita(limite: number) {
  const [caixa, medir] = useState<HTMLElement | null>(null);
  const [estreita, setEstreita] = useState(false);
  useLayoutEffect(() => {
    if (!caixa) {
      return undefined;
    }

    const conferir = () => {
      const { width } = caixa.getBoundingClientRect();
      setEstreita(width > 0 && width < limite);
    };
    conferir();
    const observador = typeof ResizeObserver === "undefined" ? null : new ResizeObserver(conferir);
    observador?.observe(caixa);
    return () => observador?.disconnect();
  }, [caixa, limite]);
  return [medir, estreita] as const;
}
