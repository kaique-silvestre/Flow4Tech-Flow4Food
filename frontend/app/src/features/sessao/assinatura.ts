import { useQuery } from "@tanstack/react-query";
import { api, useSessao } from "./sessao";

type AcessoDaAssinatura = "total" | "leitura" | "nenhum";

export interface EstadoDaAssinatura {
  estado: string;
  acesso: AcessoDaAssinatura;
  modo: string | null;
  motivo: string | null;
  diasRestantesDoTeste: number | null;
  emTolerancia: boolean;
  fimDaTolerancia: string | null;
  leituraAte: string | null;
  texto: string | null;
  contato: { email: string; telefone: string };
}

/**
 * What the subscription of the organization allows (GET /assinatura/estado, F4-0286). The SERVER decides the access on every request; this only shows why: the banner of the trial and of the tolerance, the
 * read-only warning and the screen of an organization with no access. Until it is known (and if it cannot be read) the screen stays as it is: the server refuses what the subscription does not allow anyway.
 */
export function useEstadoDaAssinatura() {
  const sessao = useSessao();
  const unidade = sessao.status === "ativa" ? sessao.unidadeAtivaId : null;
  return useQuery<EstadoDaAssinatura>({
    queryKey: ["assinatura-estado", unidade],
    queryFn: async () => {
      const { data } = await api.GET("/assinatura/estado");
      if (!data) {
        throw new Error("assinatura");
      }

      return {
        estado: data.estado,
        acesso: data.acesso === "leitura" || data.acesso === "nenhum" ? data.acesso : "total",
        modo: data.modo,
        motivo: data.motivo,
        diasRestantesDoTeste: data.diasRestantesDoTeste === null ? null : Number(data.diasRestantesDoTeste),
        emTolerancia: data.emTolerancia,
        fimDaTolerancia: data.fimDaTolerancia,
        leituraAte: data.leituraAte,
        texto: data.texto,
        contato: data.contato,
      };
    },
    enabled: unidade !== null,
    staleTime: 60_000,
    retry: false,
  });
}
