// Impersonation in the Control Tower (F4-0288): the HTTP contract of `/control/api/organizacoes/{id}/impersonacao` and `/control/api/administradores/{id}/politica-de-impersonacao`.
// Types come from the generated contract; the session, the CSRF header and the single renewal are the ones of `../../api`.
import type { components } from "@flow4tech/api-client";
import { useQuery } from "@tanstack/react-query";
import { chamar } from "../../api";

type Esquemas = components["schemas"];
export type Situacao = Esquemas["ImpersonacaoSituacaoResponse"];
export type Pedida = Esquemas["ImpersonacaoPedidaResponse"];
export type Politica = Esquemas["PoliticaDeImpersonacaoResponse"];

export type Modo = "leitura" | "escrita";

/** What went wrong in the words of the server's codes; the screen decides the sentence. */
export type Recusa =
  | "impersonacao-desligada"
  | "modo-nao-permitido"
  | "tempo-excedido"
  | "motivo-obrigatorio"
  | "conta-inativa"
  | "super-protegido"
  | "invalido"
  | "nao-encontrada"
  | "sem-permissao"
  | "erro";

export type Resultado<T> = { ok: true; valor: T } | { ok: false; recusa: Recusa };

export const chaves = {
  situacao: (organizacao: string) => ["control", "impersonacao", "situacao", organizacao] as const,
  politica: (administrador: string) => ["control", "impersonacao", "politica", administrador] as const,
};

const rotaDaOrganizacao = (organizacao: string) =>
  `/control/api/organizacoes/${encodeURIComponent(organizacao)}/impersonacao`;
const rotaDaPolitica = (administrador: string) =>
  `/control/api/administradores/${encodeURIComponent(administrador)}/politica-de-impersonacao`;

async function lerJson<T>(caminho: string): Promise<T> {
  const resposta = await chamar(caminho);
  if (!resposta.ok) {
    throw new Error(`${caminho} ${resposta.status}`);
  }

  return (await resposta.json()) as T;
}

export const useSituacao = (organizacao: string, habilitada: boolean) =>
  useQuery({
    queryKey: chaves.situacao(organizacao),
    queryFn: () => lerJson<Situacao>(rotaDaOrganizacao(organizacao)),
    enabled: habilitada,
    retry: false,
  });

export const usePolitica = (administrador: string, habilitada: boolean) =>
  useQuery({
    queryKey: chaves.politica(administrador),
    queryFn: () => lerJson<Politica>(rotaDaPolitica(administrador)),
    enabled: habilitada,
    retry: false,
  });

async function enviar<T>(metodo: "POST" | "PUT", caminho: string, corpo: unknown): Promise<Resultado<T>> {
  let resposta: Response;
  try {
    resposta = await chamar(caminho, { method: metodo, body: JSON.stringify(corpo) });
  } catch {
    return { ok: false, recusa: "erro" };
  }

  if (resposta.ok) {
    return { ok: true, valor: (await resposta.json()) as T };
  }

  const codigo = ((await resposta.json().catch(() => ({}))) as { codigo?: string }).codigo;
  if (resposta.status === 404) {
    return { ok: false, recusa: "nao-encontrada" };
  }

  if (resposta.status === 403 && codigo === undefined) {
    return { ok: false, recusa: "sem-permissao" };
  }

  const conhecida: readonly string[] = [
    "impersonacao-desligada",
    "modo-nao-permitido",
    "tempo-excedido",
    "motivo-obrigatorio",
    "conta-inativa",
    "super-protegido",
    "invalido",
  ];
  return { ok: false, recusa: codigo !== undefined && conhecida.includes(codigo) ? (codigo as Recusa) : "erro" };
}

export interface Pedido {
  contaId: string;
  modo: Modo;
  /** Null only for the free administrator (no time limit). */
  minutos: number | null;
  motivo: string;
}

export const pedirImpersonacao = (organizacao: string, pedido: Pedido) =>
  enviar<Pedida>("POST", rotaDaOrganizacao(organizacao), pedido);

export interface NovaPolitica {
  permiteEscrita: boolean;
  minutosMaximos: number;
  motivoObrigatorio: boolean;
}

export const definirPolitica = (administrador: string, politica: NovaPolitica) =>
  enviar<Politica>("PUT", rotaDaPolitica(administrador), politica);
