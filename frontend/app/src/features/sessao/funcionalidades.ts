import { useQuery } from "@tanstack/react-query";
import { api, useSessao } from "./sessao";

export interface Funcionalidades {
  /** True when the area is on for this organization and unit. Until the answer is known (and if it cannot be read) nothing is hidden: the server refuses an area that is off either way. */
  ligada: (funcionalidade: string) => boolean;
  /** For an area that is born off: false until the server says it is on, so a screen that is off never flashes. */
  ligadaComCerteza: (funcionalidade: string) => boolean;
}

/** The areas the platform has on for the session's organization and unit (GET /funcionalidades). Only HIDES what the server would refuse (F4-0283). */
export function useFuncionalidades(): Funcionalidades {
  const sessao = useSessao();
  const unidade = sessao.status === "ativa" ? sessao.unidadeAtivaId : null;
  const consulta = useQuery({
    queryKey: ["funcionalidades", unidade],
    queryFn: async () => {
      const { data } = await api.GET("/funcionalidades");
      if (!data) {
        throw new Error("funcionalidades");
      }

      return new Set(data.ligadas);
    },
    enabled: unidade !== null,
    staleTime: 60_000,
  });
  return {
    ligada: (funcionalidade) => consulta.data?.has(funcionalidade) ?? true,
    ligadaComCerteza: (funcionalidade) => consulta.data?.has(funcionalidade) ?? false,
  };
}
