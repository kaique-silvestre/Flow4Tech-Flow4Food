import type { components } from "@flow4tech/api-client";
import { useMutation, useQuery } from "@tanstack/react-query";
import { api } from "../sessao/sessao";

export type Pedido = components["schemas"]["PedidoDeRelatorio"];
export type Periodo = components["schemas"]["PeriodoLongo"];

/** A request still being prepared is read again every few seconds; a finished one is not. */
export const emAndamento = (estado: string) => estado === "pendente" || estado === "processando";

export function usePedido(id: string | undefined) {
  return useQuery({
    queryKey: ["relatorios", "pedido", id],
    enabled: id !== undefined,
    refetchInterval: (q) => (q.state.data && !emAndamento(q.state.data.estado) ? false : 2000),
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/periodo/pedidos/{id}", {
        params: { path: { id: id ?? "" } },
      });
      if (response.status === 404) {
        return null;
      }

      if (!data) {
        throw new Error("pedido");
      }

      return data;
    },
  });
}

export type Pedida = { pedido: Pedido } | { periodo: Periodo } | { recusado: true };

/** Up to 62 days answers at once; longer is a request the server prepares. */
export function usePedirPeriodo() {
  return useMutation({
    mutationFn: async (corpo: { de: string; ate: string }): Promise<Pedida> => {
      const { data, response } = await api.POST("/relatorios/periodo", { body: corpo });
      if (!data) {
        return { recusado: true };
      }

      return response.status === 202 ? { pedido: data as Pedido } : { periodo: data as Periodo };
    },
  });
}

export function useComparativo(de: string, ate: string, enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "comparativo", de, ate],
    enabled,
    queryFn: async () => {
      const { data } = await api.GET("/relatorios/comparativo-unidades", { params: { query: { de, ate } } });
      if (!data) {
        throw new Error("comparativo");
      }

      return data;
    },
  });
}
