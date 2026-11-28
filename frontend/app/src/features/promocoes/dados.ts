import { api } from "../sessao/sessao";
import { mensagemDeErro, paraRegra, type Regra } from "./logica";

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
export class Recusado extends Error {}

export const CHAVE_DAS_PROMOCOES = ["promocoes"] as const;

export async function carregarPromocoes(): Promise<Regra[]> {
  const { data, response } = await api.GET("/promocoes");
  if (response.status === 403) {
    throw new Recusado();
  }

  if (!data) {
    throw new Error("promocoes");
  }

  return data.map(paraRegra);
}

/** The answer of one write; `status` 0 = the request never got an answer. */
export type Envio = { ok: true } | { ok: false; status: number; mensagem: string };

export async function enviar(
  chamada: () => Promise<{ response: Response; error?: { codigo: string } | undefined }>,
): Promise<Envio> {
  try {
    const { response, error } = await chamada();
    return response.ok
      ? { ok: true }
      : { ok: false, status: response.status, mensagem: mensagemDeErro(response.status, error?.codigo) };
  } catch {
    return { ok: false, status: 0, mensagem: "Sem conexão. Tente de novo." };
  }
}
