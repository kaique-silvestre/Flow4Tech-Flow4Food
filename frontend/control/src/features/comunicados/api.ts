// Announcements of the Control Tower (F4-0284): the HTTP contract of /control/api/comunicados.
import { chamar } from "../../api";

export interface Resumo {
  id: string;
  titulo: string;
  corpo: string;
  tipo: string;
  paraTodas: boolean;
  publicadoEm: string;
  expiraEm: string;
  estado: "vigente" | "expirado";
  autor: string;
  organizacoes: number;
  usuarios: number;
  lidos: number;
}

interface OrganizacaoComLeitura {
  organizacaoId: string;
  nome: string;
  usuarios: number;
  lidos: number;
}

interface Leitura {
  organizacaoId: string;
  usuarioId: string;
  nome: string;
  lidoEm: string;
}

export interface Detalhe {
  resumo: Resumo;
  organizacoes: OrganizacaoComLeitura[];
  leituras: Leitura[];
}

export interface Publicacao {
  titulo: string;
  corpo: string;
  tipo: string;
  paraTodas: boolean;
  organizacoes: string[];
  expiraEm: string;
}

export const CHAVE_DOS_COMUNICADOS = ["control", "comunicados"] as const;

async function ler<T>(caminho: string): Promise<T> {
  const resposta = await chamar(caminho);
  if (!resposta.ok) {
    throw new Error(`${caminho} ${resposta.status}`);
  }

  return (await resposta.json()) as T;
}

export const listar = () => ler<Resumo[]>("/control/api/comunicados");

export const obter = (id: string) => ler<Detalhe>(`/control/api/comunicados/${encodeURIComponent(id)}`);

export const listarOrganizacoes = async () =>
  (await ler<{ itens: { id: string; nome: string }[] }>("/control/api/organizacoes?tamanho=100&situacao=todas")).itens;

export type ResultadoDaPublicacao =
  | { tipo: "ok" }
  | { tipo: "invalida" }
  | { tipo: "escopo" }
  | { tipo: "nao-encontrada" }
  | { tipo: "sem-permissao" }
  | { tipo: "erro" };

export async function publicar(p: Publicacao): Promise<ResultadoDaPublicacao> {
  const resposta = await chamar("/control/api/comunicados", { method: "POST", body: JSON.stringify(p) });
  if (resposta.ok) {
    return { tipo: "ok" };
  }

  switch (resposta.status) {
    case 400:
      return { tipo: "invalida" };
    case 403:
      return { tipo: "sem-permissao" };
    case 404:
      return { tipo: "nao-encontrada" };
    case 409:
      return { tipo: "escopo" };
    default:
      return { tipo: "erro" };
  }
}
