import { useEffect, useState, useSyncExternalStore } from "react";

/** Whether the browser believes it has a connection. It only says "no" when the device knows it is offline; a request that fails anyway is handled where it is made. */
export function useOnline(): boolean {
  const [online, setOnline] = useState(() => navigator.onLine);
  useEffect(() => {
    const ligar = () => setOnline(true);
    const desligar = () => setOnline(false);
    window.addEventListener("online", ligar);
    window.addEventListener("offline", desligar);
    return () => {
      window.removeEventListener("online", ligar);
      window.removeEventListener("offline", desligar);
    };
  }, []);
  return online;
}

const ouvintes = new Set<() => void>();
let desatualizada: string | null = null;

function definir(frase: string | null) {
  desatualizada = frase;
  for (const ouvir of ouvintes) {
    ouvir();
  }
}

function assinar(ouvir: () => void) {
  ouvintes.add(ouvir);
  return () => {
    ouvintes.delete(ouvir);
  };
}

/** A screen whose actions are not queued says what on it may be old without a connection. The banner of the app writes it, so there is still only one. */
export function useTelaQuePodeDesatualizar(frase: string | null) {
  useEffect(() => {
    definir(frase);
    return () => definir(null);
  }, [frase]);
}

export const useFraseDeDesatualizacao = () => useSyncExternalStore(assinar, () => desatualizada);
