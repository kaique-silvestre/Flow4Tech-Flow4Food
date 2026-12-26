import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { dormir, esperaDoBackoff, lerEventos } from "../comandas/fluxo";
import { uuidv7 } from "../comandas/uuid";
import { api } from "../sessao/sessao";
import { CHAVE_DA_IMPRESSAO } from "./dados";
import { imprimirPapel, type Papel } from "./imprimir";

/** What the stream says of a paper (`TrabalhoNaEstacaoDto`; events are not in the contract). `tentativa` goes up when somebody asks for it again. */
interface Trabalho {
  id: string;
  tentativa: number;
}

/** What this device keeps: the name it gave itself, the printer beside it and whether it was printing (so it goes on by itself after the page is reopened). */
export interface EstacaoGuardada {
  id: string;
  impressoraId: string | null;
  ligada: boolean;
}

const CHAVE_DA_ESTACAO = "f4t-cozinha-estacao";
const CHAVE_DOS_PAPEIS = "f4t-cozinha-estacao-papeis";
const PAPEIS_GUARDADOS = 200;

function lerGuardado(chave: string): unknown {
  try {
    return JSON.parse(window.localStorage.getItem(chave) ?? "null");
  } catch {
    return null;
  }
}

function guardar(chave: string, valor: unknown) {
  try {
    window.localStorage.setItem(chave, JSON.stringify(valor));
  } catch {
    // Private mode: it lasts until the page closes.
  }
}

export function lerEstacao(): EstacaoGuardada {
  const dado = (lerGuardado(CHAVE_DA_ESTACAO) ?? {}) as Partial<EstacaoGuardada>;
  if (typeof dado.id === "string") {
    return {
      id: dado.id,
      impressoraId: typeof dado.impressoraId === "string" ? dado.impressoraId : null,
      ligada: dado.ligada === true,
    };
  }

  const nova = { id: uuidv7(), impressoraId: null, ligada: false };
  guardar(CHAVE_DA_ESTACAO, nova);
  return nova;
}

export const guardarEstacao = (estacao: EstacaoGuardada) => guardar(CHAVE_DA_ESTACAO, estacao);

/**
 * The papers this device already sent to its printer. A paper is noted BEFORE it is printed ("indo") and again when the browser finished ("foi"): after a lost connection the one that went is only confirmed,
 * and the one the page closed in the middle of is neither printed again nor confirmed, because nobody knows; the server gives it up and the screen offers to print it again.
 */
type Andamento = "indo" | "foi";
const lerPapeis = () => new Map((lerGuardado(CHAVE_DOS_PAPEIS) as [string, Andamento][] | null) ?? []);
function anotarPapel(chave: string, andamento: Andamento) {
  const papeis = lerPapeis();
  papeis.delete(chave);
  papeis.set(chave, andamento);
  guardar(CHAVE_DOS_PAPEIS, [...papeis].slice(-PAPEIS_GUARDADOS));
}

export type EstadoDaEstacao =
  | "conectando"
  | "pronta"
  | "reconectando"
  | "impressora-desligada"
  | "sem-permissao"
  | "outra-aba";

export interface PapelImpresso {
  papel: Papel;
  as: Date;
}

class SemConexao extends Error {}

/** Takes one paper, prints it and says so. Null when there was nothing to print; throws when the server cannot be reached. */
async function tratar(trabalho: Trabalho, estacaoId: string): Promise<Papel | null> {
  const chave = `${trabalho.id}:${trabalho.tentativa}`;
  const params = { path: { trabalhoId: trabalho.id } };
  const antes = lerPapeis().get(chave);
  if (antes === "indo") {
    return null;
  }

  let papel: Papel | null = null;
  if (antes === undefined) {
    const { data, response } = await api.POST("/cozinha/estacao/trabalhos/{trabalhoId}/retirar", {
      params,
      body: { estacaoId },
    });
    if (response.status >= 500) {
      throw new SemConexao();
    }

    if (!data) {
      // Another station took it, or it is no longer to be printed.
      return null;
    }

    papel = data;
    // The number of the paper handed out: asked for again meanwhile, it is already the next one.
    const entregue = `${papel.id}:${papel.tentativa}`;
    anotarPapel(entregue, "indo");
    await imprimirPapel(papel);
    anotarPapel(entregue, "foi");
  }

  const { response } = await api.POST("/cozinha/estacao/trabalhos/{trabalhoId}/confirmar", {
    params,
    body: { estacaoId, tentativa: papel?.tentativa ?? trabalho.tentativa },
  });
  if (response.status >= 500) {
    throw new SemConexao();
  }

  return papel;
}

/** Keeps the screen of the device on while it prints, where the browser lets it. Returns what lets it go. */
function manterAcesa(): () => void {
  let trava: { release: () => Promise<void> } | undefined;
  let solta = false;
  const pedir = async () => {
    try {
      if (document.visibilityState === "visible" && !solta) {
        trava = await navigator.wakeLock?.request("screen");
      }
    } catch {
      // Low battery or not allowed: the device's own setting decides.
    }
  };
  void pedir();
  document.addEventListener("visibilitychange", pedir);
  return () => {
    solta = true;
    document.removeEventListener("visibilitychange", pedir);
    void trava?.release().catch(() => undefined);
  };
}

/** Runs `trabalho` in one tab of this browser at a time: two tabs share the name of the station and would print twice. */
async function numaAbaSo(sinal: AbortSignal, ocupada: () => void, trabalho: () => Promise<void>): Promise<void> {
  if (!("locks" in navigator)) {
    return trabalho();
  }

  for (;;) {
    const consegui = await navigator.locks.request("f4t-cozinha-estacao", { ifAvailable: true }, async (trava) => {
      if (trava) {
        await trabalho();
      }

      return trava !== null;
    });
    if (consegui || sinal.aborted) {
      return;
    }

    ocupada();
    await dormir(3000, sinal);
    if (sinal.aborted) {
      return;
    }
  }
}

/**
 * The printing station: while `ligada`, listens for the papers of one printer and prints them one at a time, in the order they were asked for. The server says again, on every connection, what is still to be
 * dealt with, so whatever goes wrong here ends in closing the stream and opening it again.
 */
export function useEstacao(estacaoId: string, impressoraId: string | null, ligada: boolean) {
  const queryClient = useQueryClient();
  const [estado, setEstado] = useState<EstadoDaEstacao>("conectando");
  const [impressos, setImpressos] = useState<PapelImpresso[]>([]);
  const cliente = useRef(queryClient);
  cliente.current = queryClient;

  useEffect(() => {
    if (!ligada || !impressoraId) {
      return;
    }

    setEstado("conectando");
    const controle = new AbortController();
    const { signal } = controle;
    const apagar = manterAcesa();

    async function escutar() {
      let falhas = 0;
      while (!signal.aborted) {
        let leitor: ReadableStreamDefaultReader<string> | undefined;
        let quebrou = false;
        // One at a time, and each only once per connection.
        const vistos = new Set<string>();
        let fila: Promise<void> = Promise.resolve();
        const enfileirar = (trabalho: Trabalho) => {
          const chave = `${trabalho.id}:${trabalho.tentativa}`;
          if (vistos.has(chave)) {
            return;
          }

          vistos.add(chave);
          fila = fila.then(async () => {
            if (quebrou || signal.aborted) {
              return;
            }

            try {
              const papel = await tratar(trabalho, estacaoId);
              if (papel) {
                setImpressos((antes) => [{ papel, as: new Date() }, ...antes].slice(0, 5));
              }

              void cliente.current.invalidateQueries({ queryKey: CHAVE_DA_IMPRESSAO });
            } catch {
              quebrou = true;
              await leitor?.cancel().catch(() => undefined);
            }
          });
        };

        try {
          const { response } = await api.GET("/cozinha/estacao/fluxo", {
            params: { query: { impressoraId: impressoraId as string, estacaoId } },
            parseAs: "stream",
            signal,
          });
          if (response.status === 404 || response.status === 403) {
            setEstado(response.status === 404 ? "impressora-desligada" : "sem-permissao");
            return;
          }

          if (!response.ok || !response.body) {
            throw new SemConexao();
          }

          leitor = response.body.pipeThrough(new TextDecoderStream()).getReader();
          let resto = "";
          let firme = false;
          for (;;) {
            const { done, value } = await leitor.read();
            if (done) {
              break;
            }

            const lido = lerEventos(resto, value);
            resto = lido.resto;
            for (const evento of lido.eventos) {
              const dados = evento.dados as unknown;
              if (evento.nome === "resync") {
                firme = true;
                setEstado("pronta");
                for (const t of (dados as { trabalhos: Trabalho[] }).trabalhos) {
                  enfileirar(t);
                }
              } else if (evento.nome === "trabalho") {
                enfileirar(dados as Trabalho);
              }
            }
          }

          if (!firme) {
            throw new SemConexao();
          }
        } catch {
          quebrou ||= !signal.aborted;
        }

        // The one being printed ends before the next connection, which would hear of it again.
        await fila;
        if (signal.aborted) {
          return;
        }

        falhas = quebrou ? falhas + 1 : 0;
        if (quebrou) {
          setEstado("reconectando");
        }

        await dormir(esperaDoBackoff(falhas), signal);
      }
    }

    void numaAbaSo(signal, () => setEstado("outra-aba"), escutar);
    return () => {
      controle.abort();
      apagar();
    };
  }, [estacaoId, impressoraId, ligada]);

  return { estado, impressos };
}
