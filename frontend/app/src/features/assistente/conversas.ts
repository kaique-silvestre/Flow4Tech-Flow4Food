import type { components } from "@flow4tech/api-client";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { lerEventos } from "../comandas/fluxo";
import { api } from "../sessao/sessao";
import type { Proposta } from "./CartaoDaAcao";

type Troca = components["schemas"]["TrocaDoAssistenteDto"];
type Conversa = components["schemas"]["ConversaCompletaDoAssistenteDto"];

export const CHAVE_DAS_CONVERSAS = ["assistente", "conversas"] as const;
const chaveDa = (id: string | null) => ["assistente", "conversa", id] as const;

/** Said to who asked, who may not be the one that looks after the AI account. */
const FALHAS: Record<string, string> = {
  "sem-credito": "A conta de IA da casa está sem crédito. Avise quem cuida das configurações.",
  "muitos-pedidos": "Muitas perguntas ao mesmo tempo. Espere um minuto e tente de novo.",
  "provedor-fora": "O assistente não conseguiu responder agora. Tente de novo em alguns minutos.",
  "limite-do-dia": "Você chegou ao limite de perguntas de hoje. Amanhã dá para perguntar de novo.",
  "teto-do-mes":
    "A casa chegou ao limite de uso do assistente neste mês. Ele volta no dia 1º, ou antes se o limite aumentar.",
  "sem-conexao": "Sem conexão. Tente de novo.",
  recusou: "O assistente não pode responder a isso. Tente perguntar de outro jeito.",
};

export function motivoDaFalha(codigo: string | null | undefined): string {
  return FALHAS[codigo ?? ""] ?? "A conta de IA da casa precisa de atenção. Avise quem cuida das configurações.";
}

/** Asking again now would get the same answer. */
export const acabouOUso = (codigo: string | null | undefined) => codigo === "limite-do-dia" || codigo === "teto-do-mes";

export function useConversas() {
  return useQuery({
    queryKey: CHAVE_DAS_CONVERSAS,
    queryFn: async () => {
      const { data } = await api.GET("/assistente/conversas");
      if (!data) {
        throw new Error("conversas");
      }

      return data;
    },
  });
}

/** A card that waits for another one falls with it, as on the server. */
function comAsMudadas(troca: Troca, mudadas: Record<string, Proposta>): Troca {
  const propostas: Proposta[] = [];
  for (const guardada of troca.propostas) {
    const p = mudadas[guardada.id] ?? guardada;
    const mae = propostas.find((m) => m.id === p.dependeDe)?.estado;
    const caiu = p.estado === "pendente" && (mae === "descartada" || mae === "vencida");
    propostas.push(caiu ? { ...p, estado: "vencida" } : p);
  }

  return { ...troca, propostas };
}

/** One conversation: what is kept, and the answer being written now. `atual` is the open one, `abrir` says that another one is. */
export function useConversa(atual: string | null, abrir: (id: string | null) => void) {
  const cliente = useQueryClient();
  const [viva, setViva] = useState<{ conversa: string | null; troca: Troca } | null>(null);
  /** The cards the person already acted on here, over what was read before. */
  const [mudadas, setMudadas] = useState<Record<string, Proposta>>({});
  const controle = useRef<AbortController>(null);
  const aberta = useRef(atual);
  aberta.current = atual;

  const guardada = useQuery({
    queryKey: chaveDa(atual),
    enabled: atual !== null,
    // What was just written here is already right: no need to ask for it again at once.
    staleTime: 30_000,
    // Written by another screen, or by a page that was reloaded: it ends soon.
    refetchInterval: ({ state }) => (state.data?.trocas.at(-1)?.estado === "andamento" ? 2000 : false),
    queryFn: async () => {
      const { data, response } = await api.GET("/assistente/conversas/{conversaId}", {
        params: { path: { conversaId: atual ?? "" } },
      });
      if (response.status === 404) {
        return null;
      }

      if (!data) {
        throw new Error("conversa");
      }

      return data;
    },
  });

  // Leaving stops the answer: nobody would read it.
  useEffect(() => () => controle.current?.abort(), []);

  async function perguntar(texto: string) {
    controle.current?.abort();
    const parar = new AbortController();
    controle.current = parar;
    let conversa = aberta.current;
    let troca: Troca = {
      id: "",
      pergunta: texto,
      resposta: "",
      telas: [],
      propostas: [],
      estado: "andamento",
      falha: null,
    };
    const mostrar = (mudou: Partial<Troca>) => {
      troca = { ...troca, ...mudou };
      if (controle.current === parar) {
        setViva({ conversa, troca });
      }
    };
    mostrar({});
    try {
      const opcoes = { body: { texto }, parseAs: "stream", signal: parar.signal } as const;
      const { response, error } = conversa
        ? await api.POST("/assistente/conversas/{conversaId}/perguntas", {
            ...opcoes,
            params: { path: { conversaId: conversa } },
          })
        : await api.POST("/assistente/conversas", opcoes);
      if (!response.ok || !response.body) {
        mostrar({ estado: "falhou", falha: (error as { codigo?: string } | undefined)?.codigo ?? "provedor-fora" });
        return;
      }

      const leitor = response.body.pipeThrough(new TextDecoderStream()).getReader();
      let resto = "";
      while (troca.estado === "andamento") {
        const { done, value } = await leitor.read();
        if (done) {
          mostrar({ estado: "interrompida" });
          break;
        }

        const lido = lerEventos(resto, value);
        resto = lido.resto;
        for (const { nome, dados } of lido.eventos) {
          const evento = dados as Record<string, string>;
          if (nome === "inicio") {
            conversa = evento["conversaId"] ?? null;
            const id = conversa ?? "";
            cliente.setQueryData<Conversa>(chaveDa(id), (c) => c ?? { id, titulo: texto, trocas: [] });
            mostrar({ id: evento["trocaId"] ?? "" });
            if (controle.current === parar) {
              abrir(id);
            }
          } else if (nome === "texto") {
            mostrar({ resposta: troca.resposta + evento["texto"] });
          } else if (nome === "tela") {
            mostrar({ telas: [...troca.telas, { nome: evento["nome"] ?? "", caminho: evento["caminho"] ?? "" }] });
          } else if (nome === "proposta") {
            mostrar({ propostas: [...troca.propostas, dados as Proposta] });
          } else if (nome === "fim") {
            mostrar({ estado: evento["estado"] ?? "completa", falha: evento["falha"] ?? null });
          }
        }
      }
    } catch {
      mostrar(parar.signal.aborted ? { estado: "interrompida" } : { estado: "falhou", falha: "sem-conexao" });
    } finally {
      // From here on it is one more exchange of the conversation. One that never started stays on the screen only.
      if (conversa && troca.id) {
        cliente.setQueryData<Conversa>(
          chaveDa(conversa),
          (c) => c && { ...c, trocas: [...c.trocas.filter((t) => t.id !== troca.id), troca] },
        );
        void cliente.invalidateQueries({ queryKey: CHAVE_DAS_CONVERSAS });
        if (controle.current === parar) {
          setViva(null);
        }
      }
    }
  }

  const agora = viva?.conversa === atual ? viva.troca : null;
  const trocas = (guardada.data?.trocas ?? []).filter((t) => t.id !== agora?.id);
  return {
    trocas: (agora ? [...trocas, agora] : trocas).map((t) => comAsMudadas(t, mudadas)),
    respondendo: agora?.estado === "andamento",
    carregando: atual !== null && guardada.isPending,
    falhou: guardada.isError || guardada.data === null,
    perguntar,
    mudarProposta: (nova: Proposta) => {
      setMudadas((m) => ({ ...m, [nova.id]: nova }));
      void cliente.invalidateQueries({ queryKey: chaveDa(atual) });
    },
    parar: () => controle.current?.abort(),
    /** Opens another one (null: a new one); an answer being written stops. */
    trocar: (id: string | null) => {
      controle.current?.abort();
      controle.current = null;
      setViva(null);
      abrir(id);
    },
  };
}
