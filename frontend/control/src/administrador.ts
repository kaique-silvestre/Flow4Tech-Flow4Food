import { useQuery } from "@tanstack/react-query";
import { lerAdministrador } from "./api";

const CHAVE_DO_ADMINISTRADOR = ["control", "eu"] as const;

/** Who is signed in and what the platform lets them do; one request shared by the shell and every screen. */
export function useAdministrador() {
  return useQuery({ queryKey: CHAVE_DO_ADMINISTRADOR, queryFn: lerAdministrador, staleTime: 60_000 });
}
