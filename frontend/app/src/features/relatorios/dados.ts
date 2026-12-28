import { useQuery } from "@tanstack/react-query";
import { api } from "../sessao/sessao";
import { consultaDeVendas, type FiltrosDeVendas } from "./logica";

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

/** How long the kitchen and the bar took in the period, by station, hour and product. */
export function useTemposDaCozinha(i: Intervalo) {
  return useQuery({
    queryKey: ["relatorios", "tempos-da-cozinha", i.de ?? "hoje", i.ate ?? "hoje"],
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/tempos-da-cozinha", { params: { query: consulta(i) } });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("tempos-da-cozinha");
      }

      return data;
    },
  });
}

/** Which act and which kind of event leave the most (F4-0364). */
export function useRankingDeEventos(i: Intervalo) {
  return useQuery({
    queryKey: ["relatorios", "eventos", i.de, i.ate],
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/eventos", { params: { query: consulta(i) } });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("eventos");
      }

      return data;
    },
  });
}

/** Sales of each waiter in the period, with the comparison against the previous one. */
export function useVendasPorGarcom(i: Intervalo, f: FiltrosDeVendas, enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "vendas-por-garcom", i.de ?? "hoje", i.ate ?? "hoje", f.garcomId, f.metodo, f.categoriaId],
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/vendas-por-garcom", {
        params: { query: consultaDeVendas(i, f) },
      });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("vendas-por-garcom");
      }

      return data;
    },
  });
}

/** The ranking of products by quantity or by revenue. */
export function useVendasPorProduto(i: Intervalo, f: FiltrosDeVendas, enabled: boolean) {
  return useQuery({
    queryKey: [
      "relatorios",
      "vendas-por-produto",
      i.de ?? "hoje",
      i.ate ?? "hoje",
      f.garcomId,
      f.metodo,
      f.categoriaId,
      f.ordem,
    ],
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/vendas-por-produto", {
        params: { query: { ...consultaDeVendas(i, f), ordem: f.ordem } },
      });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("vendas-por-produto");
      }

      return data;
    },
  });
}

/** When the house sells most: by hour and by day of the week. */
export function usePicoDeVendas(i: Intervalo, f: FiltrosDeVendas, enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "pico", i.de ?? "hoje", i.ate ?? "hoje", f.garcomId, f.metodo, f.categoriaId],
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/pico-de-vendas", {
        params: { query: consultaDeVendas(i, f) },
      });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("pico");
      }

      return data;
    },
  });
}

/** The menu categories for the filter. Without the right to read the menu the filter says so and stays off. */
export function useCategoriasDoFiltro(enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "categorias"],
    enabled,
    staleTime: 5 * 60_000,
    queryFn: async () => {
      const { data } = await api.GET("/cardapio/categorias");
      if (!data) {
        return null;
      }

      const nomes = new Map(data.map((c) => [c.id, c.nome]));
      return data
        .filter((c) => c.ativa)
        .map((c) => ({
          id: c.id,
          nome: c.categoriaPaiId ? `${nomes.get(c.categoriaPaiId) ?? ""} › ${c.nome}` : c.nome,
        }))
        .sort((a, b) => a.nome.localeCompare(b.nome, "pt-BR"));
    },
  });
}

/** Hands a blob to the browser as a file named by the response (`content-disposition`) or by the fallback. */
export function baixar(conteudo: Blob, response: Response, nomePadrao: string) {
  const nome = /filename="?([^";]+)"?/.exec(response.headers.get("content-disposition") ?? "")?.[1] ?? nomePadrao;
  const endereco = URL.createObjectURL(conteudo);
  const ancora = document.createElement("a");
  ancora.href = endereco;
  ancora.download = nome;
  document.body.append(ancora);
  ancora.click();
  ancora.remove();
  setTimeout(() => URL.revokeObjectURL(endereco), 60_000);
}

export type RelatorioExportavel = "vendas-por-garcom" | "vendas-por-produto" | "pico-de-vendas" | "tempos-da-cozinha";
export type ResultadoDaExportacao = "ok" | "negado" | "falhou";

/** Downloads the CSV of a report with the period and filters on the screen. Needs relatorio:exportar; the server audits it. */
export function exportarRelatorio(
  relatorio: RelatorioExportavel,
  i: Intervalo,
  f: FiltrosDeVendas,
): Promise<ResultadoDaExportacao> {
  return baixarCsv(relatorio, () =>
    api.GET("/relatorios/exportar", {
      params: {
        query: {
          relatorio,
          ...consultaDeVendas(i, f),
          ...(relatorio === "vendas-por-produto" ? { ordem: f.ordem } : {}),
        },
      },
      parseAs: "blob",
    }),
  );
}

/** The ranking of events has an export of its own: it belongs to the area of the event results. */
export const exportarRankingDeEventos = (i: Intervalo): Promise<ResultadoDaExportacao> =>
  baixarCsv("ranking-de-eventos", () =>
    api.GET("/relatorios/eventos/exportar", { params: { query: consulta(i) }, parseAs: "blob" }),
  );

async function baixarCsv(
  nome: string,
  pedir: () => Promise<{ data?: unknown; response: Response }>,
): Promise<ResultadoDaExportacao> {
  try {
    const { data, response } = await pedir();
    if (response.status === 403) {
      return "negado";
    }

    if (!response.ok || !data) {
      return "falhou";
    }

    baixar(data as Blob, response, `${nome}.csv`);
    return "ok";
  } catch {
    return "falhou";
  }
}

export type ResultadoDaExportacaoDeVendas = ResultadoDaExportacao | "excede-o-limite" | "invalido";

/** Downloads the two files (comandas and pagamentos) of the sales export of a period (F4-0256). Both are fetched before either is handed to the browser, so a refusal gives no half export. */
export async function exportarVendasDoPeriodo(de: string, ate: string): Promise<ResultadoDaExportacaoDeVendas> {
  try {
    const respostas = await Promise.all(
      (["comandas", "pagamentos"] as const).map((arquivo) =>
        api.GET("/relatorios/exportar-vendas", {
          params: { query: { arquivo, ...(de ? { de } : {}), ...(ate ? { ate } : {}) } },
          parseAs: "blob",
        }),
      ),
    );
    for (const { response } of respostas) {
      if (response.status === 403) {
        return "negado";
      }

      if (response.status === 422) {
        return "excede-o-limite";
      }

      if (response.status === 400) {
        return "invalido";
      }
    }

    if (respostas.some(({ response, data }) => !response.ok || !data)) {
      return "falhou";
    }

    respostas.forEach(({ data, response }, i) => {
      baixar(data as Blob, response, `vendas-${i === 0 ? "comandas" : "pagamentos"}.csv`);
    });
    return "ok";
  } catch {
    return "falhou";
  }
}

export type OpcoesDoDre = { regime: "competencia" | "caixa"; unidades: string[] };
export const DRE_PADRAO: OpcoesDoDre = { regime: "competencia", unidades: [] };

const opcoesDoDre = (o: OpcoesDoDre) => ({
  regime: o.regime,
  ...(o.unidades.length > 0 ? { unidades: o.unidades } : {}),
});

/** The DRE of the period against the one before it and the same period a year ago, in the chosen regime and units. Cost fields are absent without the right to see costs (or with incomplete cost). */
export function useDre(i: Intervalo, o: OpcoesDoDre, enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "dre", i.de ?? "hoje", i.ate ?? "hoje", o.regime, o.unidades],
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/dre", {
        params: { query: { ...consulta(i), ...opcoesDoDre(o) } },
      });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("dre");
      }

      return data;
    },
  });
}

/** What makes up one line of the DRE (an expense group, the operator fees, the CMV). */
export function useComposicaoDoDre(i: Intervalo, o: OpcoesDoDre, linha: string | null) {
  return useQuery({
    queryKey: ["relatorios", "dre", "composicao", linha, i.de ?? "hoje", i.ate ?? "hoje", o.regime, o.unidades],
    enabled: linha !== null,
    queryFn: async () => {
      const { data } = await api.GET("/relatorios/dre/composicao", {
        params: { query: { ...consulta(i), ...opcoesDoDre(o), linha: linha ?? "" } },
      });
      if (!data) {
        throw new Error("composicao");
      }

      return data;
    },
  });
}

/** The units the caller can put side by side in the DRE. */
export function useUnidadesDoDre(enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "dre", "unidades"],
    enabled,
    queryFn: async () => (await api.GET("/unidades")).data ?? [],
  });
}

/** The approved counts of the unit, newest first: the two ends of the theoretical x real comparison. */
export function useContagensAprovadas(enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "custos", "contagens"],
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/estoque/contagens");
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("contagens");
      }

      return data.filter((c) => c.situacao === "aprovada");
    },
  });
}

/** Theoretical x real cost per supply between two approved counts (the final one may be "today"). */
export function useCmvTeoricoXReal(inicialId: string, finalId: string, enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "custos", "teorico-x-real", inicialId, finalId],
    enabled: enabled && inicialId !== "",
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/cmv-teorico-x-real", {
        params: { query: { contagemInicialId: inicialId, ...(finalId ? { contagemFinalId: finalId } : {}) } },
      });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("cmv-teorico-x-real");
      }

      return data;
    },
  });
}

/** Menu engineering matrix of the period (needs the right to see costs). */
export function useEngenhariaDeCardapio(i: Intervalo, enabled: boolean) {
  return useQuery({
    queryKey: ["relatorios", "engenharia-de-cardapio", i.de ?? "hoje", i.ate ?? "hoje"],
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/engenharia-de-cardapio", {
        params: { query: consulta(i) },
      });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("engenharia-de-cardapio");
      }

      return data;
    },
  });
}
