import { useQuery } from "@tanstack/react-query";
import { listar, type Plano } from "./api";

export const CHAVE_DOS_PLANOS = ["control", "planos"] as const;

export function usePlanos(habilitado = true) {
  return useQuery<Plano[]>({ queryKey: CHAVE_DOS_PLANOS, queryFn: listar, enabled: habilitado, retry: false });
}
