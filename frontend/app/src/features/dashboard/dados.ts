import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "../sessao/sessao";

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
export class Recusado extends Error {}

const CHAVE_DO_DASHBOARD = ["dashboard", "painel"] as const;
const CHAVE_DA_CONFIGURACAO = ["dashboard", "configuracao"] as const;

/** Everything the caller may see today, in one answer; a section absent from it is not for them. */
export function useDashboard(enabled: boolean) {
  return useQuery({
    queryKey: CHAVE_DO_DASHBOARD,
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/dashboard");
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("dashboard");
      }

      return data;
    },
  });
}

/** The names behind the waiter ids. A nicety: without the right to read accounts the screen says "Garçom" without a name. */
export function useNomesDasContas(enabled: boolean) {
  return useQuery({
    queryKey: ["dashboard", "contas"],
    enabled,
    staleTime: 5 * 60_000,
    queryFn: async () => {
      const { data } = await api.GET("/contas");
      return new Map((data ?? []).map((c) => [c.id, c.nome]));
    },
  });
}

export function useConfiguracao(enabled: boolean) {
  return useQuery({
    queryKey: CHAVE_DA_CONFIGURACAO,
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/dashboard/widgets");
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("configuracao");
      }

      return data;
    },
  });
}

/** The custom profiles of the organization, for their names. Without the right to read profiles the screen lists only those that already have a choice. */
export function usePerfis(enabled: boolean) {
  return useQuery({
    queryKey: ["dashboard", "perfis"],
    enabled,
    queryFn: async () => {
      const { data } = await api.GET("/perfis");
      return data ?? [];
    },
  });
}

/** What the server answered to a write, as the words the screen shows (never why a right is missing). */
function falhaDaGravacao(status: number): string {
  if (status === 403) {
    return "Você não tem permissão para configurar o dashboard.";
  }

  if (status === 404) {
    return "Este perfil não existe mais. Atualize a página.";
  }

  if (status === 400) {
    return "Algum dos widgets escolhidos não existe mais. Atualize a página.";
  }

  return "Não foi possível salvar. Tente novamente.";
}

export class FalhaDaGravacao extends Error {
  constructor(readonly status: number) {
    super(falhaDaGravacao(status));
  }
}

export function useDefinirWidgets() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ perfilId, widgets }: { perfilId: string; widgets: string[] }) => {
      const { response } = await api.PUT("/relatorios/dashboard/widgets/{perfilId}", {
        params: { path: { perfilId } },
        body: { widgets },
      });
      if (!response.ok) {
        throw new FalhaDaGravacao(response.status);
      }
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["dashboard"] }),
  });
}

export function useRestaurarWidgets() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (perfilId: string) => {
      const { response } = await api.DELETE("/relatorios/dashboard/widgets/{perfilId}", {
        params: { path: { perfilId } },
      });
      if (!response.ok) {
        throw new FalhaDaGravacao(response.status);
      }
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["dashboard"] }),
  });
}
