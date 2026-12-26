import { useEffect, useRef, useState } from "react";
import { usePreferencia } from "../comandas/web/preferencias";

/** Two short notes, made here: no file to download. */
function tocarSom(audio: AudioContext) {
  for (const [nota, atraso] of [
    [880, 0],
    [1175, 0.16],
  ] as const) {
    const inicio = audio.currentTime + atraso;
    const tom = audio.createOscillator();
    const volume = audio.createGain();
    tom.frequency.value = nota;
    volume.gain.setValueAtTime(0.25, inicio);
    volume.gain.exponentialRampToValueAtTime(0.001, inicio + 0.3);
    tom.connect(volume).connect(audio.destination);
    tom.start(inicio);
    tom.stop(inicio + 0.3);
  }
}

/**
 * A short sound when an order arrives, on unless turned off on this device. `todos` are the orders on the queue (undefined while it loads) and `daPraca` the ones on the screen: only a new one of these is
 * heard. The browser keeps a page silent until its first touch: meanwhile `mudo` is true.
 */
export function useSomDePedidoNovo(todos: string[] | undefined, daPraca: ReadonlySet<string>) {
  const [ligado, definir] = usePreferencia("f4t-cozinha-som", (guardado) => guardado !== false);
  const [mudo, definirMudo] = useState(true);
  const audio = useRef<AudioContext | null>(null);
  const vistos = useRef<Set<string> | null>(null);

  useEffect(() => {
    if (!ligado || typeof AudioContext === "undefined") {
      return;
    }

    const contexto = new AudioContext();
    audio.current = contexto;
    const conferir = () => definirMudo(contexto.state !== "running");
    const acordar = () => void contexto.resume();
    conferir();
    contexto.addEventListener("statechange", conferir);
    // After the click reached its button: the touch on "Toque para ouvir o som" still finds the page silent and does not turn the sound off.
    document.addEventListener("click", acordar);
    return () => {
      contexto.removeEventListener("statechange", conferir);
      document.removeEventListener("click", acordar);
      audio.current = null;
      void contexto.close();
    };
  }, [ligado]);

  useEffect(() => {
    if (!todos) {
      return;
    }

    const novo = todos.some((id) => vistos.current && !vistos.current.has(id) && daPraca.has(id));
    vistos.current = new Set([...(vistos.current ?? []), ...todos]);
    if (novo && audio.current?.state === "running") {
      tocarSom(audio.current);
    }
  });

  return {
    ligado,
    mudo,
    /** The touch that wakes the sound up does not turn it off. */
    alternar: () => {
      if (!(ligado && mudo)) {
        definir(!ligado);
      }
    },
  };
}
