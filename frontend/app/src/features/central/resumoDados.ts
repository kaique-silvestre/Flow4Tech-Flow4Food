import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "../sessao/sessao";

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
export class Recusado extends Error {}

/** The list of people is another right (reading accounts): the picker says so instead of "não foi possível". */
export class SemPermissaoParaPessoas extends Error {}

const CHAVE = ["resumo-do-dia"] as const;

/** The summary of a day (none: the newest) with the days that have one. A day asked that has no summary is `semResumo`, not an error. */
export function useResumoDoDia(dia: string | undefined, enabled: boolean) {
  return useQuery({
    queryKey: [...CHAVE, "dia", dia ?? "recente"],
    enabled,
    // Changing the day keeps the old one on screen until the new one arrives: the selector does not blink away.
    placeholderData: keepPreviousData,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/resumo-do-dia", {
        params: { query: dia ? { dia } : {} },
      });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (response.status === 404) {
        return { dias: [] as string[], resumo: null, semResumo: true as const };
      }

      if (!data) {
        throw new Error("resumo-do-dia");
      }

      return { ...data, semResumo: false as const };
    },
  });
}

export function useDestinatarios(enabled: boolean) {
  return useQuery({
    queryKey: [...CHAVE, "destinatarios"],
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET("/relatorios/resumo-do-dia/destinatarios");
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("destinatarios");
      }

      return data;
    },
  });
}

/** The people of the organization, to pick who receives. Without the right to read accounts the picker says so, the list of recipients still works. */
export function usePessoas(enabled: boolean) {
  return useQuery({
    queryKey: [...CHAVE, "pessoas"],
    enabled,
    staleTime: 60_000,
    queryFn: async () => {
      const { data, response } = await api.GET("/contas");
      if (response.status === 403) {
        throw new SemPermissaoParaPessoas();
      }

      if (!data) {
        throw new Error(`contas ${response.status}`);
      }

      return data.filter((c) => c.ativa).map((c) => ({ id: c.id, nome: c.nome }));
    },
  });
}

function falhaDaGravacao(status: number): string {
  if (status === 403) {
    return "Você não tem permissão para escolher quem recebe o resumo.";
  }

  if (status === 404) {
    return "Esta pessoa não está mais disponível. Atualize a página.";
  }

  if (status === 400) {
    return "Alguma das seções escolhidas não existe mais. Atualize a página.";
  }

  return "Não foi possível salvar. Tente novamente.";
}

export class FalhaDaGravacao extends Error {
  constructor(readonly status: number) {
    super(falhaDaGravacao(status));
  }
}

export function useDefinirDestinatario() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ contaId, secoes, porEmail }: { contaId: string; secoes: string[]; porEmail: boolean }) => {
      const { response } = await api.PUT("/relatorios/resumo-do-dia/destinatarios/{contaId}", {
        params: { path: { contaId } },
        body: { secoes, porEmail },
      });
      if (!response.ok) {
        throw new FalhaDaGravacao(response.status);
      }
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: CHAVE }),
  });
}

export function useRemoverDestinatario() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (contaId: string) => {
      const { response } = await api.DELETE("/relatorios/resumo-do-dia/destinatarios/{contaId}", {
        params: { path: { contaId } },
      });
      // Already gone (404) is the state the person asked for.
      if (!response.ok && response.status !== 404) {
        throw new FalhaDaGravacao(response.status);
      }
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: CHAVE }),
  });
}
