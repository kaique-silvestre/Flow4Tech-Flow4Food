// The cockpit of the platform (F4-0282): /control/api/visao-geral, aggregates only. Numbers are plain numbers (the generated schema allows strings for them).
import { chamar } from "../../api";

export type Nivel = "critico" | "atencao" | "info";
type SituacaoDoUso = "em_teste" | "ativa" | "suspensa" | "bloqueada" | "encerrada";

export interface Dia {
  dia: string;
  comandas: number;
}

export interface Atencao {
  organizacaoId: string;
  nome: string;
  nivel: Nivel;
  motivo: string;
}

export interface Uso {
  organizacaoId: string;
  nome: string;
  situacao: SituacaoDoUso;
  unidades: number;
  usuarios: number;
  comandasHoje: number;
  comandasNoPeriodo: number;
  ultimoAcesso: string | null;
}

/** The revenue (F4-0287), in integer cents; only for an administrator who may see billing, else null. */
interface Receita {
  mrrEmCentavos: number;
  emAtrasoEmCentavos: number;
  moeda: string;
}

export interface VisaoGeral {
  receita?: Receita | null;
  ativas: number;
  emTeste: number | null;
  emTesteAcabando: number | null;
  emAtraso: number;
  comandasHoje: number;
  serie: Dia[];
  atencao: Atencao[];
  uso: Uso[];
  total: number;
  pagina: number;
  tamanho: number;
}

export interface Filtro {
  busca: string;
  situacao: "todas" | SituacaoDoUso | "em-atraso";
  pagina: number;
}

export const TAMANHO = 10;

export async function lerVisaoGeral(filtro: Filtro): Promise<VisaoGeral> {
  const consulta = new URLSearchParams({
    pagina: String(filtro.pagina),
    tamanho: String(TAMANHO),
    situacao: filtro.situacao,
  });
  if (filtro.busca.trim() !== "") {
    consulta.set("busca", filtro.busca.trim());
  }

  const resposta = await chamar(`/control/api/visao-geral?${consulta.toString()}`);
  if (!resposta.ok) {
    throw new Error(`control ${resposta.status}`);
  }

  return (await resposta.json()) as VisaoGeral;
}
