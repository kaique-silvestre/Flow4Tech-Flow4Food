import { useQuery } from "@tanstack/react-query";
import { useFuncionalidades } from "../sessao/funcionalidades";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";

/** What this person sees of the assistant: the chat, the invitation to set it up (only who can), or nothing: also while it is not known, so it never flashes. */
export function useAssistente(): { visto: "chat" | "convite" | null; carregado: boolean } {
  const permissoes = usePermissoes();
  const areas = useFuncionalidades();
  const usa = areas.ligadaComCerteza("assistente") && permissoes.pode("ia:usar");
  const situacao = useQuery({
    queryKey: ["assistente", "situacao"],
    enabled: usa,
    staleTime: 60_000,
    queryFn: async () => {
      const { data } = await api.GET("/assistente/situacao");
      if (!data) {
        throw new Error("assistente");
      }

      return data.pronto;
    },
  });
  return {
    visto:
      !usa || situacao.data === undefined
        ? null
        : situacao.data
          ? "chat"
          : permissoes.pode("ia:configurar-chave")
            ? "convite"
            : null,
    // `ligada` answers true while the areas are not known.
    carregado: usa
      ? !situacao.isPending
      : permissoes.carregado && !(areas.ligada("assistente") && permissoes.pode("ia:usar")),
  };
}
