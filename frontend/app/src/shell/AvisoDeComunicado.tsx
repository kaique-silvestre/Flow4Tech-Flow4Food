import { Button, Notice } from "@flow4tech/design-system";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, useSessao } from "../features/sessao/sessao";

const CHAVE = "comunicados";

/**
 * The announcement of the platform (F4-0284): the newest one this person has not read, once, above the screen. "Entendi" marks it read (it does not come back, and an expired one never shows). A failure to
 * read or to mark leaves the screen as it is: an announcement never blocks the work.
 */
export function AvisoDeComunicado() {
  const sessao = useSessao();
  const unidade = sessao.status === "ativa" ? sessao.unidadeAtivaId : null;
  const queryClient = useQueryClient();
  const consulta = useQuery({
    queryKey: [CHAVE, unidade],
    queryFn: async () => {
      const { data } = await api.GET("/comunicados");
      if (!data) {
        throw new Error("comunicados");
      }

      return data;
    },
    enabled: unidade !== null,
    staleTime: 5 * 60_000,
  });
  const marcar = useMutation({
    mutationFn: async (comunicadoId: string) => {
      const { response } = await api.POST("/comunicados/{comunicadoId}/lido", { params: { path: { comunicadoId } } });
      if (!response.ok && response.status !== 404) {
        throw new Error("lido");
      }
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: [CHAVE] }),
  });
  const aviso = consulta.data?.[0];
  if (aviso === undefined) {
    return null;
  }

  return (
    <Notice
      tone={aviso.tipo === "manutencao" ? "warning" : "info"}
      title={aviso.titulo}
      action={
        <Button variant="secondary" loading={marcar.isPending} onClick={() => marcar.mutate(aviso.id)}>
          Entendi
        </Button>
      }
    >
      {aviso.corpo}
    </Notice>
  );
}
