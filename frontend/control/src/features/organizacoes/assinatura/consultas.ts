import { useQuery } from "@tanstack/react-query";
import { CHAVE_DAS_ORGANIZACOES } from "../consultas";
import { obterAssinatura } from "./api";

// Under the key of the organizations: every act that invalidates the card refreshes the tab too.
export const useAssinatura = (organizacao: string) =>
  useQuery({
    queryKey: [...CHAVE_DAS_ORGANIZACOES, "assinatura", organizacao],
    queryFn: () => obterAssinatura(organizacao),
    retry: false,
  });
