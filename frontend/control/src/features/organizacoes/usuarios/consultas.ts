import { useQuery } from "@tanstack/react-query";
import { CHAVE_DAS_ORGANIZACOES } from "../consultas";
import { listarPerfis, listarUsuarios } from "./api";

// Under the key of the organizations: every act that invalidates the card refreshes these too.
export const useUsuarios = (organizacao: string) =>
  useQuery({
    queryKey: [...CHAVE_DAS_ORGANIZACOES, "usuarios", organizacao],
    queryFn: () => listarUsuarios(organizacao),
    retry: false,
  });

export const usePerfis = (organizacao: string) =>
  useQuery({
    queryKey: [...CHAVE_DAS_ORGANIZACOES, "perfis", organizacao],
    queryFn: () => listarPerfis(organizacao),
    retry: false,
  });
