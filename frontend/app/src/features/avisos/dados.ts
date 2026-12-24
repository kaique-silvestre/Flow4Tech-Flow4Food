import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect } from "react";
import { esperaDoBackoff, lerEventos } from "../comandas/fluxo";
import { api } from "../sessao/sessao";

export type Aba = "acoes" | "avisos";

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
export class Recusado extends Error {}

const CHAVE = ["avisos"] as const;

/** The notices of one tab and the two counters of the bell (always the caller's own; the server scopes them). */
export function useAvisos(aba: Aba, enabled: boolean) {
  return useQuery({
    queryKey: [...CHAVE, "lista", aba],
    enabled,
    placeholderData: keepPreviousData,
    queryFn: async () => {
      const { data } = await api.GET("/avisos", { params: { query: { aba } } });
      if (!data) {
        throw new Error("avisos");
      }

      return {
        acoes: Number(data.contadores.acoes),
        avisos: Number(data.contadores.avisos),
        itens: data.itens,
      };
    },
  });
}

/** Marks the given notices (none: all of them) as read. */
export function useMarcarLidos() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (ids?: string[]) => {
      const { response } = await api.POST("/avisos/lidos", { body: ids ? { ids } : {} });
      if (!response.ok) {
        throw new Error("lidos");
      }
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: CHAVE }),
  });
}

/**
 * The stream of counters (`GET /avisos/fluxo`), read with the session's fetch (EventSource cannot send the Authorization header). Any `avisos` event reloads the lists; the server ends the
 * stream every few minutes, so it is simply reopened after a backoff step. Closed when the bell leaves.
 */
export function useFluxoDeAvisos(ativo: boolean) {
  const queryClient = useQueryClient();
  useEffect(() => {
    if (!ativo) {
      return;
    }

    const controle = new AbortController();
    const { signal } = controle;
    void (async () => {
      let falhas = 0;
      while (!signal.aborted) {
        try {
          const { response } = await api.GET("/avisos/fluxo", { parseAs: "stream", signal });
          if (!response.ok || !response.body) {
            throw new Error("fluxo");
          }

          falhas = 0;
          const leitor = response.body.pipeThrough(new TextDecoderStream()).getReader();
          let resto = "";
          for (;;) {
            const { done, value } = await leitor.read();
            if (done) {
              break;
            }

            const lido = lerEventos(resto, value);
            resto = lido.resto;
            if (lido.eventos.some((e) => e.nome === "avisos")) {
              void queryClient.invalidateQueries({ queryKey: CHAVE });
            }
          }
        } catch {
          if (signal.aborted) {
            return;
          }

          falhas += 1;
        }

        await new Promise<void>((resolver) => {
          const timer = setTimeout(resolver, esperaDoBackoff(Math.max(falhas, 1)));
          signal.addEventListener("abort", () => (clearTimeout(timer), resolver()), { once: true });
        });
      }
    })();
    return () => controle.abort();
  }, [ativo, queryClient]);
}

export function useTiposDeAviso(enabled: boolean) {
  return useQuery({
    queryKey: [...CHAVE, "destinatarios"],
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/avisos/destinatarios");
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("destinatarios");
      }

      return data.tipos;
    },
  });
}

export type Ajuste = { perfilId: string; recebe: boolean };

export function useDefinirDestinatarios() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ tipo, perfis }: { tipo: string; perfis: Ajuste[] }) => {
      const { response } = await api.PUT("/avisos/destinatarios", { body: { tipo, perfis } });
      if (!response.ok) {
        throw new Error(String(response.status));
      }
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: [...CHAVE, "destinatarios"] }),
  });
}

export function usePerfis(enabled: boolean) {
  return useQuery({
    queryKey: ["perfis", "lista-simples"],
    enabled,
    queryFn: async () => {
      const { data } = await api.GET("/perfis");
      if (!data) {
        throw new Error("perfis");
      }

      return data.filter((p) => p.ativo).map((p) => ({ id: p.id, nome: p.nome }));
    },
  });
}
