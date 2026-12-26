import type { components } from "@flow4tech/api-client";
import { api } from "../../sessao/sessao";
import {
  type Camada,
  type CorpoDoItem,
  type Entrada,
  type Escopo,
  entradaDoSistema,
  type ItemDoCalendario,
  type Lembrete,
  mensagemDeErro,
  type Ocorrencia,
} from "./logica";

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
class Recusado extends Error {}

export const CHAVE_DO_CALENDARIO = ["calendario"] as const;

export async function carregarOcorrencias(de: string, ate: string, soUnidadeAtiva: boolean): Promise<Ocorrencia[]> {
  const { data, response } = await api.GET("/calendario", { params: { query: { de, ate, soUnidadeAtiva } } });
  if (response.status === 403) {
    throw new Recusado();
  }

  if (!data) {
    throw new Error("calendario");
  }

  return data;
}

/** The layers of the system for the window; a layer the person may not see simply does not come, nothing to handle. */
export async function carregarSistema(de: string, ate: string, camadas: readonly Camada[]): Promise<Entrada[]> {
  const { data } = await api.GET("/calendario/sistema", { params: { query: { de, ate, camadas: camadas.join(",") } } });
  if (!data) {
    throw new Error("sistema");
  }

  return data.map(entradaDoSistema);
}

export type Configuracao = components["schemas"]["ConfiguracaoDoCalendarioDto"];

export const CHAVE_DA_CONFIGURACAO = [...CHAVE_DO_CALENDARIO, "configuracao"] as const;

/** The switches of the organization: the layers it shows and the kinds of notice that become markers. */
export async function carregarConfiguracao(): Promise<Configuracao> {
  const { data } = await api.GET("/calendario/configuracao");
  if (!data) {
    throw new Error("configuracao");
  }

  return data;
}

/** Null = the change was not saved. */
export async function definirMostrar(alvo: "camadas" | "avisos", chave: string, mostrar: boolean) {
  try {
    const { data } =
      alvo === "camadas"
        ? await api.PUT("/calendario/configuracao/camadas/{camada}", {
            params: { path: { camada: chave } },
            body: { mostrar },
          })
        : await api.PUT("/calendario/configuracao/avisos/{tipo}", {
            params: { path: { tipo: chave } },
            body: { mostrar },
          });
    return data ?? null;
  } catch {
    return null;
  }
}

/** Hands over the reminders due now, each once; a failed poll is just tried again at the next beat. */
export async function receberLembretes(): Promise<Lembrete[]> {
  try {
    const { data } = await api.POST("/calendario/lembretes/receber");
    return data ?? [];
  } catch {
    return [];
  }
}

export async function carregarItem(id: string): Promise<ItemDoCalendario> {
  const { data } = await api.GET("/calendario/itens/{id}", { params: { path: { id } } });
  if (!data) {
    throw new Error("item");
  }

  return data;
}

/** Unit names are a nicety: without them an item still says whether it is the unit's or the whole organization's. */
export async function carregarUnidades(): Promise<{ id: string; nome: string }[]> {
  const { data } = await api.GET("/unidades");
  return data ?? [];
}

/** The answer of one write; `status` 0 = the request never got an answer. */
export type Envio = { ok: true } | { ok: false; status: number; codigo: string | undefined; mensagem: string };

async function enviar(
  chamada: () => Promise<{ response: Response; error?: { codigo: string } | undefined }>,
): Promise<Envio> {
  try {
    const { response, error } = await chamada();
    return response.ok
      ? { ok: true }
      : {
          ok: false,
          status: response.status,
          codigo: error?.codigo,
          mensagem: mensagemDeErro(response.status, error?.codigo),
        };
  } catch {
    return { ok: false, status: 0, codigo: undefined, mensagem: "Sem conexão. Tente de novo." };
  }
}

export const criarItem = (item: CorpoDoItem): Promise<Envio> =>
  enviar(() => api.POST("/calendario/itens", { body: item }));

export const alterarItem = (
  id: string,
  item: CorpoDoItem,
  versao: number,
  escopo: Escopo,
  dataOcorrencia: string | undefined,
): Promise<Envio> =>
  enviar(() =>
    api.PUT("/calendario/itens/{id}", {
      params: { path: { id } },
      body: { item, escopo, versao, ...(dataOcorrencia ? { dataOcorrencia } : {}) },
    }),
  );

export const excluirItem = (
  id: string,
  escopo: Escopo,
  dataOcorrencia: string | undefined,
  versao: number,
): Promise<Envio> =>
  enviar(() =>
    api.DELETE("/calendario/itens/{id}", {
      params: { path: { id }, query: { escopo, versao, ...(dataOcorrencia ? { dataOcorrencia } : {}) } },
    }),
  );

export const concluirTarefa = (id: string, data: string, concluida: boolean): Promise<Envio> =>
  enviar(() => api.POST("/calendario/itens/{id}/concluir", { params: { path: { id } }, body: { data, concluida } }));

export const confirmarPresenca = (id: string, resposta: "aceito" | "recusado"): Promise<Envio> =>
  enviar(() => api.POST("/calendario/itens/{id}/confirmar", { params: { path: { id } }, body: { resposta } }));
