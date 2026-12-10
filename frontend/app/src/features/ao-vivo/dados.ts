import type { components } from "@flow4tech/api-client";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState, useSyncExternalStore } from "react";
import { esperaDoBackoff, lerEventos } from "../comandas/fluxo";
import { api } from "../sessao/sessao";
import type { Conexao } from "./logica";

export type Painel = components["schemas"]["PainelAoVivo"];

/** A refusal by right is a bare 403 (or `negado`): the screen says "sem permissão" and never why. */
export class Recusado extends Error {}

const chaveDoPainel = (consolidado: boolean) => ["ao-vivo", "painel", consolidado] as const;

/** The first picture of the house, while the stream is still opening (and the only one if it never opens). */
export function usePainelAoVivo(ativo: boolean, consolidado: boolean) {
  return useQuery({
    queryKey: chaveDoPainel(consolidado),
    enabled: ativo,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/ao-vivo", { params: { query: { consolidado } } });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("ao-vivo");
      }

      return data;
    },
  });
}

const assinarRede = (avisar: () => void) => {
  window.addEventListener("online", avisar);
  window.addEventListener("offline", avisar);
  return () => {
    window.removeEventListener("online", avisar);
    window.removeEventListener("offline", avisar);
  };
};

/** A stream that stayed up this long counts as healthy even if it ended (the server closes it every few minutes on purpose). */
const ESTAVEL_MS = 5000;

const dormir = (ms: number, sinal: AbortSignal) =>
  new Promise<void>((resolver) => {
    const timer = setTimeout(resolver, ms);
    sinal.addEventListener(
      "abort",
      () => {
        clearTimeout(timer);
        resolver();
      },
      { once: true },
    );
  });

/**
 * Keeps the panel live while `ativo`: one SSE stream (`GET /relatorios/ao-vivo/fluxo`) read with the session's fetch (EventSource cannot send the Authorization header). Every `painel` event replaces
 * the panel in the cache. The server ends the stream after a few minutes: the screen reopens it at once (one short pause) and it stays "ao vivo"; only a real failure becomes "reconectando", with a growing
 * backoff. A refusal (403) stops the stream for good. Closed when the screen leaves or the view (unit or consolidated) changes.
 */
export function useFluxoDoPainel(
  ativo: boolean,
  consolidado: boolean,
  esperar: (ms: number, sinal: AbortSignal) => Promise<void> = dormir,
) {
  const queryClient = useQueryClient();
  const [estado, definirEstado] = useState<"conectando" | "ao-vivo" | "reconectando">("conectando");
  const [recusado, definirRecusado] = useState(false);
  const online = useSyncExternalStore(
    assinarRede,
    () => navigator.onLine,
    () => true,
  );

  useEffect(() => {
    if (!ativo) {
      return;
    }

    definirEstado("conectando");
    definirRecusado(false);
    const controle = new AbortController();
    const { signal } = controle;
    const chave = chaveDoPainel(consolidado);

    void (async () => {
      let falhas = 0;
      while (!signal.aborted) {
        try {
          const { response } = await api.GET("/relatorios/ao-vivo/fluxo", {
            params: { query: { consolidado } },
            parseAs: "stream",
            signal,
          });
          if (response.status === 403) {
            definirRecusado(true);
            return;
          }

          if (!response.ok || !response.body) {
            throw new Error("fluxo");
          }

          const leitor = response.body.pipeThrough(new TextDecoderStream()).getReader();
          let resto = "";
          const abriuEm = Date.now();
          let firme = false;
          for (;;) {
            const { done, value } = await leitor.read();
            if (done) {
              break;
            }

            const lido = lerEventos(resto, value);
            resto = lido.resto;
            for (const evento of lido.eventos) {
              if (evento.nome === "painel") {
                // The server sends the whole panel on opening: only now is the stream really up.
                firme = true;
                falhas = 0;
                definirEstado("ao-vivo");
                queryClient.setQueryData(chave, evento.dados as unknown as Painel);
              }
            }
          }

          if (Date.now() - abriuEm >= ESTAVEL_MS) {
            falhas = 0;
          } else if (!firme) {
            throw new Error("fluxo-instavel");
          }
        } catch {
          if (signal.aborted) {
            return;
          }

          falhas += 1;
          definirEstado("reconectando");
        }

        await esperar(esperaDoBackoff(falhas), signal);
      }
    })();

    return () => controle.abort();
  }, [ativo, consolidado, queryClient, esperar]);

  const conexao: Conexao = !online ? "sem-rede" : estado;
  return { conexao, recusado };
}
