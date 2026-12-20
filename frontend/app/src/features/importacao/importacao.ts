import type { components } from "@flow4tech/api-client";
import { type Arquivo, type ErroDeLinha, type Falha, mensagemDoCodigo, SEM_PERMISSAO } from "../cardapio/importacao";
import { api } from "../sessao/sessao";

type Esquemas = components["schemas"];

/** The four register sheets that share one flow: customers, open commissions, open bills and product recipes (fichas técnicas). */
export type TipoDeCadastro = "clientes" | "comissoes" | "contas" | "fichas";

export interface ResumoDeCadastro {
  criados: number;
  atualizados: number;
  semMudanca: number;
  totalCentavos: number;
}

export interface ItemDaPrevia {
  linha: number;
  chave: string;
  acao: string;
}

export interface PreviaDeCadastro {
  valida: boolean;
  erros: ErroDeLinha[];
  itens: ItemDaPrevia[];
  resumo: ResumoDeCadastro;
}

export interface ModeloDeCadastro {
  colunas: string[];
  exemploCsv: string;
  bytesMaximos: number;
  linhasMaximas: number;
}

const SEM_CONEXAO = "Sem conexão. Seu arquivo continua aqui; tente de novo quando a internet voltar.";
const n = (v: number | string): number => Number(v);

const MENSAGEM_DO_CODIGO: Record<string, string> = {
  "cadastro-desatualizado":
    "Os cadastros mudaram enquanto você conferia. Escolha o arquivo de novo para refazer a prévia.",
  "cliente-com-fiado":
    "Não dá para desfazer: algum cliente desta importação já tem fiado. Quite ou ajuste o fiado antes de tentar de novo.",
  "comissao-ja-paga": "Não dá para desfazer: alguma comissão desta importação já foi paga.",
  "conta-com-pagamento": "Não dá para desfazer: alguma conta desta importação já tem pagamento.",
  "fichas-ocupadas":
    "Há vendas em andamento e as fichas não puderam ser alteradas agora. Nada foi gravado: tente de novo em alguns segundos.",
  "ficha-ja-usada-em-venda":
    "Não dá para desfazer: algum produto desta importação já foi vendido com a ficha nova, e o custo dessa venda ficou registrado. Para mudar a ficha, edite no produto.",
  "ficha-alterada-depois":
    "Não dá para desfazer: alguma ficha desta importação foi editada depois. Desfazer apagaria essa edição; ajuste a ficha direto no produto.",
  "importacao-ja-desfeita": "Esta importação já foi desfeita.",
  "importacao-nao-recente": "Só a importação mais recente pode ser desfeita, e em até 24 horas depois de feita.",
  "importacao-nao-encontrada": "Não encontramos esta importação. Ela pode já ter sido desfeita.",
};

/** The sentence for an error code of these routes; the shared codes (file too big, formula, macro) come from the menu import. */
function mensagemDeCadastro(codigo: string): string {
  return MENSAGEM_DO_CODIGO[codigo] ?? mensagemDoCodigo(codigo);
}

function codigoDe(error: unknown): string {
  return (error as { codigo?: string } | undefined)?.codigo ?? "";
}

type Resposta<T> = Promise<{ data?: T; error?: unknown; response: Response }>;

interface Rotas {
  modelo: () => Resposta<Esquemas["ModeloDaImportacaoDeCadastroDto"]>;
  previa: (corpo: { formato: "csv" | "xlsx"; conteudoBase64: string }) => Resposta<Esquemas["PreviaDeCadastroDto"]>;
  aplicar: (corpo: {
    importacaoId: string;
    formato: "csv" | "xlsx";
    conteudoBase64: string;
  }) => Resposta<Esquemas["CadastroAplicadoDto"]>;
  desfazer: (id: string) => Resposta<Esquemas["CadastroDesfeitoDto"]>;
}

const ROTAS: Record<TipoDeCadastro, Rotas> = {
  clientes: {
    modelo: () => api.GET("/clientes/importacao/modelo"),
    previa: (body) => api.POST("/clientes/importacao/previa", { body }),
    aplicar: (body) => api.POST("/clientes/importacao", { body }),
    desfazer: (importacaoId) =>
      api.POST("/clientes/importacao/{importacaoId}/desfazer", { params: { path: { importacaoId } } }),
  },
  comissoes: {
    modelo: () => api.GET("/equipe/comissoes/importacao/modelo"),
    previa: (body) => api.POST("/equipe/comissoes/importacao/previa", { body }),
    aplicar: (body) => api.POST("/equipe/comissoes/importacao", { body }),
    desfazer: (importacaoId) =>
      api.POST("/equipe/comissoes/importacao/{importacaoId}/desfazer", { params: { path: { importacaoId } } }),
  },
  contas: {
    modelo: () => api.GET("/financeiro/contas-a-pagar/importacao/modelo"),
    previa: (body) => api.POST("/financeiro/contas-a-pagar/importacao/previa", { body }),
    aplicar: (body) => api.POST("/financeiro/contas-a-pagar/importacao", { body }),
    desfazer: (importacaoId) =>
      api.POST("/financeiro/contas-a-pagar/importacao/{importacaoId}/desfazer", { params: { path: { importacaoId } } }),
  },
  fichas: {
    modelo: () => api.GET("/estoque/fichas/importacao/modelo"),
    previa: (body) => api.POST("/estoque/fichas/importacao/previa", { body }),
    aplicar: (body) => api.POST("/estoque/fichas/importacao", { body }),
    desfazer: (importacaoId) =>
      api.POST("/estoque/fichas/importacao/{importacaoId}/desfazer", { params: { path: { importacaoId } } }),
  },
};

function paraResumo(r: Esquemas["ResumoDeCadastroDto"]): ResumoDeCadastro {
  return {
    criados: n(r.criados),
    atualizados: n(r.atualizados),
    semMudanca: n(r.semMudanca),
    totalCentavos: n(r.totalCentavos),
  };
}

function paraPrevia(p: Esquemas["PreviaDeCadastroDto"]): PreviaDeCadastro {
  return {
    valida: p.valida,
    erros: p.erros.map((e) => ({ linha: n(e.linha), coluna: e.coluna, mensagem: e.mensagem })),
    itens: p.itens.map((i) => ({ linha: n(i.linha), chave: i.chave, acao: i.acao })),
    resumo: paraResumo(p.resumo),
  };
}

/** Nothing would be written: a repeated sheet, or one equal to what is stored. */
export function semEscrita(r: ResumoDeCadastro): boolean {
  return r.criados === 0 && r.atualizados === 0;
}

export function rotuloDaAcao(
  acao: string,
  atualiza = "Atualiza",
): { texto: string; tom: "success" | "warning" | "neutral" } {
  if (acao === "criar") {
    return { texto: "Novo", tom: "success" };
  }

  return acao === "atualizar" ? { texto: atualiza, tom: "warning" } : { texto: "Sem mudança", tom: "neutral" };
}

export async function carregarModeloDeCadastro(tipo: TipoDeCadastro): Promise<ModeloDeCadastro> {
  const { data, response } = await ROTAS[tipo].modelo();
  if (response.status === 403) {
    throw new Error("403");
  }

  if (!data) {
    throw new Error("modelo");
  }

  return {
    colunas: data.colunas,
    exemploCsv: data.exemploCsv,
    bytesMaximos: n(data.bytesMaximos),
    linhasMaximas: n(data.linhasMaximas),
  };
}

export async function pedirPreviaDeCadastro(
  tipo: TipoDeCadastro,
  a: Arquivo,
): Promise<{ tipo: "previa"; previa: PreviaDeCadastro } | Falha> {
  try {
    const { data, error, response } = await ROTAS[tipo].previa({
      formato: a.formato,
      conteudoBase64: a.conteudoBase64,
    });
    if (data) {
      return { tipo: "previa", previa: paraPrevia(data) };
    }

    if (response.status === 403) {
      return { tipo: "falha", mensagem: SEM_PERMISSAO, semPermissao: true };
    }

    if (response.status === 400) {
      return { tipo: "falha", mensagem: mensagemDeCadastro(codigoDe(error)), refazer: true };
    }

    return { tipo: "falha", mensagem: "Não foi possível conferir o arquivo. Tente de novo." };
  } catch {
    return { tipo: "falha", mensagem: SEM_CONEXAO, offline: true };
  }
}

export type AplicacaoDeCadastro =
  | { tipo: "aplicada"; importacaoId: string; jaAplicada: boolean; escreveu: boolean; resumo: ResumoDeCadastro }
  | { tipo: "invalida"; previa: PreviaDeCadastro }
  | Falha;

/** 201 wrote and gave an import id to undo; 200 means nothing was written (zero counts) or the id had already been applied. */
export async function aplicarCadastro(tipo: TipoDeCadastro, a: Arquivo): Promise<AplicacaoDeCadastro> {
  try {
    const { data, error, response } = await ROTAS[tipo].aplicar({
      importacaoId: a.importacaoId,
      formato: a.formato,
      conteudoBase64: a.conteudoBase64,
    });
    if (data && "resumo" in data) {
      return {
        tipo: "aplicada",
        importacaoId: data.importacaoId,
        jaAplicada: data.jaAplicada,
        escreveu: response.status === 201,
        resumo: paraResumo(data.resumo),
      };
    }

    if (response.status === 403) {
      return { tipo: "falha", mensagem: SEM_PERMISSAO, semPermissao: true };
    }

    if (response.status === 409 || response.status === 400) {
      return { tipo: "falha", mensagem: mensagemDeCadastro(codigoDe(error)), refazer: true };
    }

    if (response.status === 422) {
      const corpo = error as Esquemas["PreviaDeCadastroDto"] | undefined;
      if (corpo && "erros" in corpo) {
        return { tipo: "invalida", previa: paraPrevia(corpo) };
      }
    }

    return { tipo: "falha", mensagem: "Não foi possível importar. Tente de novo." };
  } catch {
    return { tipo: "falha", mensagem: SEM_CONEXAO, offline: true };
  }
}

export type Desfazer = { tipo: "desfeita"; revertidos: number } | { tipo: "recusada"; mensagem: string } | Falha;

export async function desfazerCadastro(tipo: TipoDeCadastro, importacaoId: string): Promise<Desfazer> {
  try {
    const { data, error, response } = await ROTAS[tipo].desfazer(importacaoId);
    if (data) {
      return { tipo: "desfeita", revertidos: n(data.revertidos) };
    }

    if (response.status === 403) {
      return { tipo: "falha", mensagem: SEM_PERMISSAO, semPermissao: true };
    }

    if (response.status === 404 || response.status === 409) {
      return { tipo: "recusada", mensagem: mensagemDeCadastro(codigoDe(error)) };
    }

    return { tipo: "falha", mensagem: "Não foi possível desfazer. Tente de novo." };
  } catch {
    return { tipo: "falha", mensagem: SEM_CONEXAO, offline: true };
  }
}
