import type { components } from "@flow4tech/api-client";
import { type Arquivo, type ErroDeLinha, type Falha, mensagemDoCodigo, SEM_PERMISSAO } from "../cardapio/importacao";
import { api } from "../sessao/sessao";

type Esquemas = components["schemas"];

export interface ResumoDeEstoque {
  insumosCriados: number;
  insumosExistentes: number;
  fornecedoresCriados: number;
  fornecedoresExistentes: number;
  saldosLancados: number;
  saldosJaLancados: number;
}

export interface PreviaDeEstoque {
  valida: boolean;
  erros: ErroDeLinha[];
  resumo: ResumoDeEstoque;
}

export interface ModeloDeEstoque {
  exemploCsv: string;
  bytesMaximos: number;
  linhasMaximas: number;
}

const SEM_CONEXAO = "Sem conexão. Seu arquivo continua aqui; tente de novo quando a internet voltar.";
const n = (v: number | string): number => Number(v);

function mensagem(codigo: string): string {
  return codigo === "estoque-desatualizado"
    ? "O estoque mudou enquanto você conferia. Escolha o arquivo de novo para refazer a prévia."
    : mensagemDoCodigo(codigo);
}

function paraResumo(r: Esquemas["ResumoDaImportacaoDeEstoqueDto"]): ResumoDeEstoque {
  return {
    insumosCriados: n(r.insumosCriados),
    insumosExistentes: n(r.insumosExistentes),
    fornecedoresCriados: n(r.fornecedoresCriados),
    fornecedoresExistentes: n(r.fornecedoresExistentes),
    saldosLancados: n(r.saldosLancados),
    saldosJaLancados: n(r.saldosJaLancados),
  };
}

function paraPrevia(p: Esquemas["PreviaDaImportacaoDeEstoqueDto"]): PreviaDeEstoque {
  return {
    valida: p.valida,
    erros: p.erros.map((e) => ({ linha: n(e.linha), coluna: e.coluna, mensagem: e.mensagem })),
    resumo: paraResumo(p.resumo),
  };
}

/** Nothing would be created or posted: the answer of a repeated import. */
export function semMudancaDeEstoque(r: ResumoDeEstoque): boolean {
  return r.insumosCriados === 0 && r.fornecedoresCriados === 0 && r.saldosLancados === 0;
}

export function linhasDoResumoDeEstoque(r: ResumoDeEstoque) {
  return [
    { rotulo: "Insumos", novos: r.insumosCriados, existentes: r.insumosExistentes },
    { rotulo: "Fornecedores", novos: r.fornecedoresCriados, existentes: r.fornecedoresExistentes },
    { rotulo: "Saldos iniciais", novos: r.saldosLancados, existentes: r.saldosJaLancados },
  ];
}

export async function carregarModeloDeEstoque(): Promise<ModeloDeEstoque> {
  const { data, response } = await api.GET("/estoque/importacao/modelo");
  if (response.status === 403) {
    throw new Error("403");
  }

  if (!data) {
    throw new Error("modelo");
  }

  return { exemploCsv: data.exemploCsv, bytesMaximos: n(data.bytesMaximos), linhasMaximas: n(data.linhasMaximas) };
}

export async function pedirPreviaDeEstoque(a: Arquivo): Promise<{ tipo: "previa"; previa: PreviaDeEstoque } | Falha> {
  try {
    const { data, error, response } = await api.POST("/estoque/importacao/previa", {
      body: { formato: a.formato, conteudoBase64: a.conteudoBase64 },
    });
    if (data) {
      return { tipo: "previa", previa: paraPrevia(data) };
    }

    if (response.status === 403) {
      return { tipo: "falha", mensagem: SEM_PERMISSAO, semPermissao: true };
    }

    if (response.status === 400) {
      return {
        tipo: "falha",
        mensagem: mensagem((error as { codigo?: string } | undefined)?.codigo ?? ""),
        refazer: true,
      };
    }

    return { tipo: "falha", mensagem: "Não foi possível conferir o arquivo. Tente de novo." };
  } catch {
    return { tipo: "falha", mensagem: SEM_CONEXAO, offline: true };
  }
}

export type AplicacaoDeEstoque =
  | { tipo: "aplicada"; resumo: ResumoDeEstoque }
  | { tipo: "invalida"; previa: PreviaDeEstoque }
  | Falha;

/** The same file applied twice changes nothing: the server answers the second with zero created. */
export async function aplicarEstoque(a: Arquivo): Promise<AplicacaoDeEstoque> {
  try {
    const { data, error, response } = await api.POST("/estoque/importacao", {
      body: { formato: a.formato, conteudoBase64: a.conteudoBase64 },
    });
    if (data && "resumo" in data) {
      return { tipo: "aplicada", resumo: paraResumo(data.resumo) };
    }

    if (response.status === 403) {
      return { tipo: "falha", mensagem: SEM_PERMISSAO, semPermissao: true };
    }

    if (response.status === 409 || response.status === 400) {
      return {
        tipo: "falha",
        mensagem: mensagem((error as { codigo?: string } | undefined)?.codigo ?? ""),
        refazer: true,
      };
    }

    if (response.status === 422) {
      const corpo = error as Esquemas["PreviaDaImportacaoDeEstoqueDto"] | undefined;
      if (corpo && "erros" in corpo) {
        return { tipo: "invalida", previa: paraPrevia(corpo) };
      }
    }

    return { tipo: "falha", mensagem: "Não foi possível importar. Tente de novo." };
  } catch {
    return { tipo: "falha", mensagem: SEM_CONEXAO, offline: true };
  }
}
