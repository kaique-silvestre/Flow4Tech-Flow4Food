import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { type Ficha, type FiltroDaLista, listar, obter } from "./api";

export const CHAVE_DAS_ORGANIZACOES = ["control", "organizacoes"] as const;

export function useLista(filtro: FiltroDaLista) {
  return useQuery({
    queryKey: [...CHAVE_DAS_ORGANIZACOES, "lista", filtro],
    queryFn: () => listar(filtro),
    placeholderData: keepPreviousData,
  });
}

export function useFicha(id: string) {
  return useQuery<Ficha>({
    queryKey: [...CHAVE_DAS_ORGANIZACOES, "ficha", id],
    queryFn: () => obter(id),
    retry: false,
  });
}
