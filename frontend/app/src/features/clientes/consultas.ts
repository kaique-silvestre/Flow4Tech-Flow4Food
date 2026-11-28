import type { components } from "@flow4tech/api-client";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { paraComanda } from "../comandas/tipos";
import { api } from "../sessao/sessao";

export type Cliente = components["schemas"]["ClienteDto"];

/** The server returns at most this many customers per search (GestaoDeClientes.LimiteDaBusca). */
export const LIMITE_DA_BUSCA = 50;

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
export class Recusado extends Error {}

/** The customers that match the text (name, or phone digits); the server masks what the caller may not see. The previous rows stay while a new search loads. The text never goes to the address bar (it may be a phone). */
export function useClientes(busca: string, enabled: boolean) {
  return useQuery({
    queryKey: ["clientes", "lista", busca],
    enabled,
    placeholderData: keepPreviousData,
    queryFn: async () => {
      const { data, response } = await api.GET("/clientes", { params: { query: busca ? { busca } : {} } });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("clientes");
      }

      return data;
    },
  });
}

export const chaveDoCliente = (id: string) => ["clientes", "um", id] as const;

/** One record, `null` when there is none. Nothing of it stays in memory after the panel closes, so reopening always starts from what the server says now. */
export function useCliente(id: string) {
  return useQuery<Cliente | null>({
    queryKey: chaveDoCliente(id),
    gcTime: 0,
    queryFn: async () => {
      const { data, response } = await api.GET("/clientes/{clienteId}", { params: { path: { clienteId: id } } });
      if (response.status === 404) {
        return null;
      }

      if (!data) {
        throw new Error("cliente");
      }

      return data;
    },
  });
}

/** The open comandas the caller sees, with the customer each one has. Under the `["comandas"]` key, so any change to the comandas refreshes it too. */
export function useComandasParaVinculo() {
  return useQuery({
    queryKey: ["comandas", "vinculo"],
    queryFn: async () => {
      const { data } = await api.GET("/comandas");
      if (!data) {
        throw new Error("comandas");
      }

      return data.map((c) => ({
        ...paraComanda(c as unknown as Record<string, unknown>),
        clienteId: c.clienteId ?? null,
      }));
    },
  });
}
