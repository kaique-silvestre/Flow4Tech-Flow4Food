import type { components } from "@flow4tech/api-client";
import { chamar } from "../../api";

/** The generated types mark every field with a default as optional and a whole number as `number | string`; the server always answers all of them as numbers, so the screen reads them so. */
type Completo<T> = [number] extends [T]
  ? number
  : T extends readonly (infer U)[]
    ? Completo<U>[]
    : T extends object
      ? { [K in keyof T]-?: Completo<NonNullable<T[K]>> }
      : T;

export type Parametros = Completo<components["schemas"]["ParametrosDaPlataforma"]>;
export type IpPermitido = Parametros["acesso"]["ips"][number];
export type ParametrosVigentes = Completo<components["schemas"]["ControlParametrosResponse"]>;
type ItemDoHistorico = Completo<components["schemas"]["ControlHistoricoDeParametrosItem"]>;
export type VersaoDoHistorico = Omit<ItemDoHistorico, "restauraVersao"> & { restauraVersao?: number | null };
type Erro = components["schemas"]["ControlParametrosErro"];

export const CHAVE_PARAMETROS = ["control", "configuracoes"] as const;
export const CHAVE_HISTORICO = ["control", "configuracoes", "historico"] as const;

export type ResultadoDaGravacao =
  | { tipo: "ok"; vigentes: ParametrosVigentes }
  | { tipo: "invalido"; problemas: Record<string, string> }
  | { tipo: "sem-mudanca" }
  | { tipo: "desatualizada"; versaoAtual: number }
  | { tipo: "sem-permissao" }
  | { tipo: "erro" };

async function ler<T>(caminho: string): Promise<T> {
  const resposta = await chamar(caminho);
  if (!resposta.ok) {
    throw new Error(`${caminho} ${resposta.status}`);
  }

  return (await resposta.json()) as T;
}

export const lerParametros = () => ler<ParametrosVigentes>("/control/api/parametros");
export const lerHistorico = () => ler<VersaoDoHistorico[]>("/control/api/parametros/historico");

/** The refusal of a write, by status: 400 carries the problems by field (`campo` -> `codigo`), 409 the version in force. */
async function gravar(caminho: string, metodo: "PUT" | "POST", corpo: unknown): Promise<ResultadoDaGravacao> {
  try {
    const resposta = await chamar(caminho, { method: metodo, body: JSON.stringify(corpo) });
    if (resposta.ok) {
      return { tipo: "ok", vigentes: (await resposta.json()) as ParametrosVigentes };
    }

    if (resposta.status === 403) {
      return { tipo: "sem-permissao" };
    }

    if (resposta.status === 400 || resposta.status === 409) {
      const erro = (await resposta.json()) as Erro;
      if (erro.codigo === "versao-desatualizada") {
        return { tipo: "desatualizada", versaoAtual: Number(erro.versaoAtual ?? 0) };
      }

      if (erro.codigo === "sem-mudanca") {
        return { tipo: "sem-mudanca" };
      }

      return { tipo: "invalido", problemas: Object.fromEntries(erro.problemas.map((p) => [p.campo, p.codigo])) };
    }

    return { tipo: "erro" };
  } catch {
    return { tipo: "erro" };
  }
}

export const salvarParametros = (versaoBase: number, motivo: string, parametros: Parametros) =>
  gravar("/control/api/parametros", "PUT", { versaoBase, motivo, parametros });

export const restaurarVersao = (versao: number, versaoBase: number, motivo: string) =>
  gravar("/control/api/parametros/restaurar", "POST", { versao, versaoBase, motivo });
