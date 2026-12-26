import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useAgora } from "../comandas/agora";
import { useFluxo } from "../comandas/fluxo";
import { useFuncionalidades } from "../sessao/funcionalidades";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";

/** What the badge says. For the floor an item the station has not started yet is already "em preparo" (prototype `kitchen`). */
export type Selo = "em-preparo" | "pronto" | "entregue" | "recusado";

const SELOS: Readonly<Record<string, Selo>> = {
  novo: "em-preparo",
  "em-preparo": "em-preparo",
  pronto: "pronto",
  entregue: "entregue",
  recusado: "recusado",
};

const CHAVE = ["cozinha", "resumo"] as const;
/** A unit without the queue has no stream: it is asked again now and then, in case somebody turned the queue on. */
const SEM_FILA_MS = 5 * 60_000;

const selosDe = (pares: (readonly [string, string | null])[]): ReadonlyMap<string, Selo> =>
  new Map(
    pares.flatMap(([id, etapa]) => {
      const selo = SELOS[etapa ?? ""];
      return selo ? [[id, selo] as const] : [];
    }),
  );

async function lerResumo() {
  const { data } = await api.GET("/cozinha/resumo");
  if (!data) {
    throw new Error("resumo-da-cozinha");
  }

  return {
    usaFila: data.usaFila,
    versao: Number(data.versao),
    tempoAlvoMs: Number(data.tempoAlvoMinutos) * 60_000,
    /** How far the server's clock is ahead of this one, in ms, measured when the answer came. */
    desvio: Date.parse(data.agora) - Date.now(),
    naoProntos: data.naoProntos.map((em) => Date.parse(em)),
    prontos: Number(data.prontos),
    comandas: selosDe(data.comandas.map((c) => [c.comandaId, c.etapa])),
    itens: selosDe(data.comandas.flatMap((c) => c.itens.map((i) => [i.itemId, i.etapa] as const))),
  };
}

type Resumo = Awaited<ReturnType<typeof lerResumo>>;

function useConsulta(refetchInterval: number | false) {
  const permissoes = usePermissoes();
  const funcionalidades = useFuncionalidades();
  const ativo = permissoes.pode("cozinha:ver-fila") && funcionalidades.ligada("cozinha");
  const { data } = useQuery({
    queryKey: CHAVE,
    enabled: ativo,
    refetchInterval,
    staleTime: 30_000,
    queryFn: lerResumo,
  });
  return ativo ? data : undefined;
}

/** The kitchen as the floor sees it, or null for who may not see the queue and in a unit that does not use it: then nothing about it is shown. */
export function useResumoDaCozinha(): Resumo | null {
  const dados = useConsulta(false);
  return dados?.usaFila ? dados : null;
}

/** Orders not ready yet, the ones among them past the target time, and the ones ready and waiting; they become late as time goes by, with no request. */
export function usePedidosNaCozinha(): { naoProntos: number; atrasados: number; prontos: number } | null {
  const resumo = useResumoDaCozinha();
  const agora = useAgora();
  return resumo
    ? {
        naoProntos: resumo.naoProntos.length,
        atrasados: resumo.naoProntos.filter((em) => agora + resumo.desvio - em > resumo.tempoAlvoMs).length,
        prontos: resumo.prontos,
      }
    : null;
}

/** Keeps the summary live for the whole app over the stream of the kitchen, and by asking every few seconds while the stream is down. Draws nothing; mounted once, by the frame. */
export function CozinhaAoVivo() {
  const cliente = useQueryClient();
  const resumo = useResumoDaCozinha();
  const reconectando = useFluxo(
    resumo !== null,
    (opcoes) => api.GET("/cozinha/fluxo", opcoes),
    ({ nome, dados }) => {
      if (nome === "resync" || Number(dados.versao) > (cliente.getQueryData<Resumo>(CHAVE)?.versao ?? 0)) {
        void cliente.invalidateQueries({ queryKey: CHAVE });
      }
    },
  );
  useConsulta(resumo === null ? SEM_FILA_MS : reconectando ? 15_000 : false);
  return null;
}
