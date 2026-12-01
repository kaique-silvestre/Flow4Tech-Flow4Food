import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import type { Comanda } from "../comandas/tipos";
import { trocarMesa } from "./consultas";
import type { MesaDoMapa } from "./tipos";

/**
 * "Trocar de mesa", the same on the map (computer) and in the sheet: choose one of the other tables of the unit, then move. It needs a connection (not queued). On a conflict the data is
 * refreshed and the chosen table stays chosen, so the person only presses Mover again; nothing they did is lost.
 */
export function useTrocaDeMesa(
  /** The comanda to move, as the list last saw it (its `versao` is what the server compares). Null when none is being moved. */
  comanda: Comanda | null,
  mesas: readonly MesaDoMapa[],
  /** The comanda is now at `mesa`. */
  onMovida: (comanda: Comanda, mesa: MesaDoMapa) => void,
) {
  const queryClient = useQueryClient();
  const [escolhida, setEscolhida] = useState<string | null>(null);
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string | undefined>(undefined);
  const comandaId = comanda?.id ?? null;

  useEffect(() => {
    if (comandaId !== null) {
      setEscolhida(null);
      setErro(undefined);
      setEnviando(false);
    }
  }, [comandaId]);

  const outras = mesas.filter((m) => m.id !== comanda?.mesaId);
  const destino = outras.find((m) => m.id === escolhida);

  async function mover() {
    if (!comanda || !destino) {
      return;
    }

    setErro(undefined);
    setEnviando(true);
    const resultado = await trocarMesa(comanda.id, destino.id, comanda.versao);
    setEnviando(false);
    if (resultado.ok) {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ["comandas"] }),
        queryClient.invalidateQueries({ queryKey: ["mesas"] }),
      ]);
      onMovida(comanda, destino);
      return;
    }

    setErro(resultado.mensagem);
    if (resultado.recarregar) {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ["comandas"] }),
        queryClient.invalidateQueries({ queryKey: ["mesas"] }),
      ]);
    }
  }

  return {
    comanda,
    atual: mesas.find((m) => m.id === comanda?.mesaId),
    outras,
    destino,
    enviando,
    erro,
    escolher: (mesaId: string) => {
      setEscolhida(mesaId);
      setErro(undefined);
    },
    mover,
  };
}

export type Troca = ReturnType<typeof useTrocaDeMesa>;
