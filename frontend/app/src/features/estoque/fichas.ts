import type { components } from "@flow4tech/api-client";
import { useQuery } from "@tanstack/react-query";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";

export type Ficha = components["schemas"]["FichaDto"];

export const CHAVE_DAS_FICHAS = ["estoque", "fichas"];

/** The recipes of the organization as the unit sees them; undefined without the permission or while loading. */
export function useFichas() {
  const permissoes = usePermissoes();
  return useQuery({
    queryKey: CHAVE_DAS_FICHAS,
    queryFn: async () => {
      const { data } = await api.GET("/estoque/fichas");
      if (!data) {
        throw new Error("fichas");
      }

      return data;
    },
    enabled: permissoes.pode("cardapio:ficha-ver"),
  });
}

export const textoDaProducao = (producao: number | string | null | undefined) =>
  producao === undefined ? "Sem ficha" : producao === null ? "Sem limite" : `${producao} un`;

export const textoDaMargem = (margem: number | string | null | undefined) =>
  margem === null || margem === undefined ? "–" : `${Math.round(Number(margem))}%`;
