import type { components } from "@flow4tech/api-client";
import type { QueryClient } from "@tanstack/react-query";
import { type Arquivo, type ErroDeLinha, type Falha, mensagemDoCodigo, SEM_PERMISSAO } from "../cardapio/importacao";
import { api } from "../sessao/sessao";

type Esquemas = components["schemas"];

/** The sheets that share one flow: customers, open commissions, open bills, product recipes (fichas técnicas) and the summarized sales history of the old system. */
export type TipoDeCadastro =
  | "clientes"
  | "comissoes"
  | "contas"
  | "fichas"
  | "historico"
  | "fornecedores"
  | "mesas"
  | "metodos-de-pagamento"
  | "saldos-iniciais";

/** The kinds served by the one bulk engine (`/importacao/{tipo}`): they have a mode, a saved column mapping and may run in the background. */
export const TIPOS_EM_MASSA = ["fornecedores", "mesas", "metodos-de-pagamento", "saldos-iniciais"] as const;
export type TipoEmMassa = (typeof TIPOS_EM_MASSA)[number];

export const ehTipoEmMassa = (t: string): t is TipoEmMassa => (TIPOS_EM_MASSA as readonly string[]).includes(t);

export type ModoDaImportacao = "criar" | "criar-e-atualizar" | "so-atualizar";

/** What the bulk kinds add to a preview or an apply: the mode and the mapping (file column to template column). */
export interface OpcoesDaImportacao {
  modo?: ModoDaImportacao;
  mapeamento?: Record<string, string> | undefined;
  salvarMapeamento?: boolean;
}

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
  /** Data rows above which the apply runs in the background (bulk kinds only). */
  linhasEmSegundoPlano?: number;
  modos?: string[];
}

/** After a register import (or its undo) every screen that reads what it changed starts again: the reports, the panel and the day summary read the imported history too. */
export async function atualizarNumeros(queryClient: QueryClient, consulta: string): Promise<void> {
  await Promise.all(
    [consulta, "relatorios", "dashboard", "resumo-do-dia"].map((chave) =>
      queryClient.invalidateQueries({ queryKey: [chave] }),
    ),
  );
}

/** The code of a refusal that says the import is already undone: the screen shows it as undone, not as a failure. */
export const JA_DESFEITA = "importacao-ja-desfeita";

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
  invalido: "Não foi possível ler as linhas deste arquivo. Baixe o modelo, confira as colunas e envie de novo.",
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
  modelo: () => Resposta<Esquemas["ModeloDaImportacaoDeCadastroDto"] | Esquemas["ModeloDaImportacaoEmMassaDto"]>;
  previa: (
    corpo: { formato: "csv" | "xlsx"; conteudoBase64: string },
    opcoes?: OpcoesDaImportacao,
  ) => Resposta<Esquemas["PreviaDeCadastroDto"]>;
  aplicar: (
    corpo: {
      importacaoId: string;
      formato: "csv" | "xlsx";
      conteudoBase64: string;
    },
    opcoes?: OpcoesDaImportacao,
  ) => Resposta<Esquemas["CadastroAplicadoDto"] | Esquemas["ExecucaoDeImportacaoDto"]>;
  desfazer: (id: string) => Resposta<Esquemas["CadastroDesfeitoDto"]>;
}

function rotasEmMassa(tipo: TipoEmMassa): Rotas {
  const params = { params: { path: { tipo } } };
  return {
    modelo: () => api.GET("/importacao/{tipo}/modelo", params),
    previa: (corpo, o) =>
      api.POST("/importacao/{tipo}/previa", {
        ...params,
        body: { ...corpo, modo: o?.modo ?? null, mapeamento: o?.mapeamento ?? null },
      }),
    aplicar: (corpo, o) =>
      api.POST("/importacao/{tipo}", {
        ...params,
        body: {
          ...corpo,
          modo: o?.modo ?? null,
          mapeamento: o?.mapeamento ?? null,
          salvarMapeamento: o?.salvarMapeamento ?? false,
        },
      }),
    desfazer: (importacaoId) => api.POST("/importacao/{importacaoId}/desfazer", { params: { path: { importacaoId } } }),
  };
}

const ROTAS: Record<TipoDeCadastro, Rotas> = {
  fornecedores: rotasEmMassa("fornecedores"),
  mesas: rotasEmMassa("mesas"),
  "metodos-de-pagamento": rotasEmMassa("metodos-de-pagamento"),
  "saldos-iniciais": rotasEmMassa("saldos-iniciais"),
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
  historico: {
    modelo: () => api.GET("/relatorios/historico-legado/importacao/modelo"),
    previa: (body) => api.POST("/relatorios/historico-legado/importacao/previa", { body }),
    aplicar: (body) => api.POST("/relatorios/historico-legado/importacao", { body }),
    desfazer: (importacaoId) =>
      api.POST("/relatorios/historico-legado/importacao/{importacaoId}/desfazer", {
        params: { path: { importacaoId } },
      }),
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

/** The days a history sheet creates, as ISO dates in order. The preview names a day line by the date alone ("15/11/2025") and the others add " · name". */
export function diasDaPrevia(itens: readonly ItemDaPrevia[]): string[] {
  return itens
    .filter((i) => i.acao === "criar" && !i.chave.includes(" · "))
    .map((i) => i.chave.split("/").reverse().join("-"))
    .sort();
}

export function diasNovosDaPrevia(itens: readonly ItemDaPrevia[]): number {
  return diasDaPrevia(itens).length;
}

const dataBr = (iso: string) => iso.split("-").reverse().join("/");

/** "3 dias, de 15/11/2025 a 17/11/2025" (or "1 dia, 15/11/2025"): which days leave the reports when an import is undone. */
export function diasEmPalavras(quantos: number, primeiro: string, ultimo: string): string {
  if (quantos === 0) {
    return "nenhum dia";
  }

  if (quantos === 1 || primeiro === ultimo) {
    return `1 dia, ${dataBr(primeiro)}`;
  }

  return `${quantos} dias, de ${dataBr(primeiro)} a ${dataBr(ultimo)}`;
}

export interface ImportacaoDoHistorico {
  id: string;
  criadoEm: string;
  criadoPorNome: string | null;
  /** The unit the import was made in: its undo removes the days of THAT unit. */
  unidadeNome: string | null;
  primeiroDia: string;
  ultimoDia: string;
  dias: number;
  totalCentavos: number;
  desfeita: boolean;
  desfeitaEm: string | null;
}

/** The imports of the history, newest first, undone ones too. `null` means the list could not be read (the screen says so; the import itself still works). */
export async function listarImportacoesDoHistorico(): Promise<ImportacaoDoHistorico[] | "sem-permissao"> {
  const { data, response } = await api.GET("/relatorios/historico-legado/importacoes");
  if (response.status === 403) {
    return "sem-permissao";
  }

  if (!data) {
    throw new Error("importacoes");
  }

  return data.importacoes.map((i) => ({
    id: i.id,
    criadoEm: i.criadoEm,
    criadoPorNome: i.criadoPorNome,
    unidadeNome: i.unidadeNome,
    primeiroDia: i.primeiroDia,
    ultimoDia: i.ultimoDia,
    dias: n(i.dias),
    totalCentavos: n(i.totalCentavos),
    desfeita: i.desfeita,
    desfeitaEm: i.desfeitaEm,
  }));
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
    ...("modos" in data ? { linhasEmSegundoPlano: n(data.linhasEmSegundoPlano), modos: data.modos } : {}),
  };
}

export async function pedirPreviaDeCadastro(
  tipo: TipoDeCadastro,
  a: Arquivo,
  opcoes?: OpcoesDaImportacao,
): Promise<{ tipo: "previa"; previa: PreviaDeCadastro } | Falha> {
  try {
    const { data, error, response } = await ROTAS[tipo].previa(
      { formato: a.formato, conteudoBase64: a.conteudoBase64 },
      opcoes,
    );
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
  | { tipo: "em-segundo-plano"; execucao: ExecucaoDeImportacao }
  | Falha;

/** 201 wrote and gave an import id to undo; 200 means nothing was written (zero counts) or the id had already been applied. */
export async function aplicarCadastro(
  tipo: TipoDeCadastro,
  a: Arquivo,
  opcoes?: OpcoesDaImportacao,
): Promise<AplicacaoDeCadastro> {
  try {
    const { data, error, response } = await ROTAS[tipo].aplicar(
      { importacaoId: a.importacaoId, formato: a.formato, conteudoBase64: a.conteudoBase64 },
      opcoes,
    );
    if (data && response.status === 202) {
      return { tipo: "em-segundo-plano", execucao: paraExecucao(data as Esquemas["ExecucaoDeImportacaoDto"]) };
    }

    if (data && "importacaoId" in data) {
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

export type Desfazer =
  | { tipo: "desfeita"; revertidos: number }
  | { tipo: "recusada"; mensagem: string; codigo: string }
  | Falha;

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
      return { tipo: "recusada", mensagem: mensagemDeCadastro(codigoDe(error)), codigo: codigoDe(error) };
    }

    return { tipo: "falha", mensagem: "Não foi possível desfazer. Tente de novo." };
  } catch {
    return { tipo: "falha", mensagem: SEM_CONEXAO, offline: true };
  }
}

export type EstadoDaExecucao = "pendente" | "executando" | "concluida" | "falhou";

export interface ExecucaoDeImportacao {
  id: string;
  estado: EstadoDaExecucao;
  progresso: number;
  totalLinhas: number;
  resumo: ResumoDeCadastro | null;
  erros: number;
  motivo: string | null;
}

function paraExecucao(e: Esquemas["ExecucaoDeImportacaoDto"]): ExecucaoDeImportacao {
  return {
    id: e.id,
    estado: e.estado as EstadoDaExecucao,
    progresso: n(e.progresso),
    totalLinhas: n(e.totalLinhas),
    resumo: e.resumo ? paraResumo(e.resumo) : null,
    erros: n(e.erros),
    motivo: e.motivo,
  };
}

export const terminou = (e: ExecucaoDeImportacao) => e.estado === "concluida" || e.estado === "falhou";

/** The state of a background import; asking again after closing the screen finds it, so nothing is lost. */
export async function lerExecucao(id: string): Promise<ExecucaoDeImportacao> {
  const { data } = await api.GET("/importacao/execucoes/{id}", { params: { path: { id } } });
  if (!data) {
    throw new Error("execucao");
  }

  return paraExecucao(data);
}

/** The CSV with the lines that stopped a background import. */
export const enderecoDosErros = (id: string) => `/importacao/execucoes/${id}/erros`;

/** The mapping saved for the kind, as template column to file column (the screen's inputs are by template column). */
export async function lerMapeamentoSalvo(tipo: TipoEmMassa): Promise<Record<string, string>> {
  const { data } = await api.GET("/importacao/{tipo}/mapeamento", { params: { path: { tipo } } });
  const salvo: Record<string, string> = {};
  for (const [arquivo, modelo] of Object.entries(data?.colunas ?? {})) {
    salvo[modelo] = arquivo;
  }

  return salvo;
}

/** The request mapping (file column to template column) from the inputs (template column to file column): only the filled ones that differ from the template name. */
export function mapeamentoDosCampos(campos: Record<string, string>): Record<string, string> | undefined {
  const m: Record<string, string> = {};
  for (const [modelo, arquivo] of Object.entries(campos)) {
    const a = arquivo.trim();
    if (a && a !== modelo) {
      m[a] = modelo;
    }
  }

  return Object.keys(m).length > 0 ? m : undefined;
}
