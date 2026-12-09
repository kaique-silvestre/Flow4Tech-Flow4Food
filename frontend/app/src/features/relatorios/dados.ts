import { useQuery } from "@tanstack/react-query";
import { api } from "../sessao/sessao";

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
export class Recusado extends Error {}

export interface FiltrosDoHistorico {
  dia: string | undefined;
  operadorId: string;
  metodo: string;
  estado: string;
  pagina: number;
  tamanho: number;
}

/** The sales of one operating day (no date: the server's "today"), pre-aggregated; an operator or method narrows it. */
export function useVendasDoDia(dia: string | undefined, enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "vendas", dia ?? "hoje"],
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/vendas-do-dia", {
        params: { query: dia ? { dia } : {} },
      });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("vendas");
      }

      return data;
    },
  });
}

/** The comandas of the day, newest first, one page at a time. */
export function useHistorico(f: FiltrosDoHistorico, enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "historico", f],
    enabled,
    placeholderData: (anterior) => anterior,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/historico-de-comandas", {
        params: {
          query: {
            ...(f.dia ? { de: f.dia, ate: f.dia } : {}),
            ...(f.operadorId ? { operadorId: f.operadorId } : {}),
            ...(f.metodo ? { metodo: f.metodo } : {}),
            ...(f.estado ? { estado: f.estado } : {}),
            limite: f.tamanho,
            deslocamento: (f.pagina - 1) * f.tamanho,
          },
        },
      });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("historico");
      }

      return data;
    },
  });
}

/** The names behind the operator ids. A nicety: without the right to read accounts the screen shows short ids. */
export function useNomesDasContas(enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "contas"],
    enabled,
    staleTime: 5 * 60_000,
    queryFn: async () => {
      const { data } = await api.GET("/contas");
      return new Map((data ?? []).map((c) => [c.id, c.nome]));
    },
  });
}

export interface Intervalo {
  de?: string | undefined;
  ate?: string | undefined;
}

const consulta = (i: Intervalo) => ({ ...(i.de ? { de: i.de } : {}), ...(i.ate ? { ate: i.ate } : {}) });

/** The cash shifts closed in the period, with expected, counted and difference as the closing wrote them. */
export function useFechamentoDeCaixa(i: Intervalo, enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "caixa", i.de ?? "hoje", i.ate ?? "hoje"],
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/fechamento-de-caixa", { params: { query: consulta(i) } });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("caixa");
      }

      return data;
    },
  });
}

/** Courtesies, gifts and stock losses with the reason and who answered for them. */
export function usePerdasECortesias(i: Intervalo, enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "perdas", i.de ?? "hoje", i.ate ?? "hoje"],
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/perdas-e-cortesias", { params: { query: consulta(i) } });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("perdas");
      }

      return data;
    },
  });
}

/** Revenue per product; cost, margin and CMV come only when the caller may see costs (the fields are absent otherwise). */
export function useCmvPorProduto(i: Intervalo, enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "cmv", i.de ?? "hoje", i.ate ?? "hoje"],
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/cmv-por-produto", { params: { query: consulta(i) } });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("cmv");
      }

      return data;
    },
  });
}
