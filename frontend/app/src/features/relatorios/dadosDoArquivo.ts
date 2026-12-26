// Archived months (F4-0319): what the server lists, the request to restore and the words of each state. Which months are archived is only what the server says.
import type { components } from "@flow4tech/api-client";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "../sessao/sessao";
import { Recusado } from "./dados";

export type MesArquivado = components["schemas"]["MesArquivadoResponse"];

export const PERMISSAO_DE_RESTAURAR = "dados:restaurar-arquivo";

/** The server takes 1 to 12 months in one request. */
export const MESES_POR_PEDIDO = 12;

const CHAVE = ["dados", "arquivos"] as const;

export function useMesesArquivados(ligado: boolean) {
  return useQuery({
    queryKey: CHAVE,
    enabled: ligado,
    // A request is served by a routine in the background: it is read again while one is waiting.
    refetchInterval: (q) => (q.state.data?.some((m) => m.situacao === "pedida") ? 15_000 : false),
    queryFn: async () => {
      const { data, response } = await api.GET("/dados/arquivos");
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("arquivos");
      }

      return data.itens;
    },
  });
}

export function usePedirRestauracao() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (meses: string[]) => {
      const { data, error, response } = await api.POST("/dados/arquivos/restauracoes", { body: { meses } });
      if (!data) {
        throw new Error(
          response.status === 403
            ? "Você não tem permissão para pedir a restauração."
            : error && "codigo" in error && error.codigo === "mes-nao-arquivado"
              ? "Este mês não está mais arquivado."
              : "Não foi possível pedir a restauração. Tente de novo.",
        );
      }

      return data.pedidos;
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: CHAVE }),
  });
}

const NOMES = new Intl.DateTimeFormat("pt-BR", { month: "long", year: "numeric", timeZone: "UTC" });

/** `2024-01` as "Janeiro de 2024". */
export function nomeDoMes(mes: string): string {
  const texto = NOMES.format(new Date(`${mes}-01T00:00:00Z`));
  return texto.charAt(0).toUpperCase() + texto.slice(1);
}

/** The months (`AAAA-MM`) a period `AAAA-MM-DD` to `AAAA-MM-DD` touches. */
export function mesesDoIntervalo(de: string, ate: string): string[] {
  const meses: string[] = [];
  let [ano = 0, mes = 0] = de.split("-").map(Number);
  while (`${ano}-${String(mes).padStart(2, "0")}` <= ate.slice(0, 7)) {
    meses.push(`${ano}-${String(mes).padStart(2, "0")}`);
    ano += mes === 12 ? 1 : 0;
    mes = mes === 12 ? 1 : mes + 1;
  }

  return meses;
}

/** Only an archived month, or one whose restoration was refused, may be asked (again). */
export const podePedir = (m: MesArquivado) => m.situacao === "arquivado" || m.situacao === "falhou";
