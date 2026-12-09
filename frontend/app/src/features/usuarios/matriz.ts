import type { components } from "@flow4tech/api-client";
import { centsFromDigits, formatBRL } from "@flow4tech/design-system";
import { AREAS, ROTULOS } from "./rotulos";

export type Matriz = components["schemas"]["MatrizDto"];
export type Coluna = components["schemas"]["ColunaDaMatrizDto"];
export type Regra = components["schemas"]["RegraDto"];

export type Estado = "concedida" | "restrita" | "bloqueada" | "nao";

const nega = (r: Regra) => r.efeito === "deny";
const daOrganizacao = (r: Regra) => r.unidadeDaRegraId === null;
const semLimite = (r: Regra) =>
  r.maxPercentual === null && r.maxValorCentavos === null && r.tetoDiarioCentavos === null;

/** The profile a following one takes rules from (one level, as the server reads it). */
export function modeloSeguido(coluna: Coluna, colunas: readonly Coluna[]): Coluna | null {
  return coluna.acompanhaModelo ? (colunas.find((c) => c.chave === coluna.modelo) ?? null) : null;
}

/** What the column says about a permission, for DISPLAY only (the server's engine is the judge): a block of the whole organization beats any allow; a limit or a rule of one unit is "restrita". */
export function situacaoNoPerfil(
  coluna: Coluna,
  colunas: readonly Coluna[],
  permissao: string,
): { estado: Estado; herdadaDe: Coluna | null } {
  const modelo = modeloSeguido(coluna, colunas);
  const doModelo = modelo?.regras.filter((r) => r.permissao === permissao) ?? [];
  const regras = [...coluna.regras.filter((r) => r.permissao === permissao), ...doModelo];
  const herdadaDe = doModelo.length > 0 ? modelo : null;
  const permite = regras.filter((r) => !nega(r));
  const geral = permite.filter(daOrganizacao);
  let estado: Estado = "restrita";
  if (regras.some((r) => nega(r) && daOrganizacao(r))) {
    estado = "bloqueada";
  } else if (permite.length === 0) {
    estado = "nao";
  } else if (!regras.some(nega) && geral.some(semLimite)) {
    estado = "concedida";
  }

  return { estado, herdadaDe };
}

/** Whether the state is a permission the profile holds, whole or in part. */
export const permitida = (estado: Estado) => estado === "concedida" || estado === "restrita";

export type Limite = "percentual" | "valor" | "teto";

const POR_VALOR: readonly Limite[] = ["valor", "teto"];
const POR_PERCENTUAL: readonly Limite[] = ["percentual", ...POR_VALOR];

/**
 * The limits the screen offers. The API accepts a limit on any allow, but the server only MEASURES an amount for these actions (percent too for discount and price; courtesy and gift are always 100%): a limit anywhere
 * else, or a percent where none is measured, fails closed and denies the action every time. A new limited action on the server is added here.
 */
const LIMITES: Readonly<Record<string, readonly Limite[]>> = {
  "caixa:aprovar-diferenca": POR_VALOR,
  "caixa:sangria": POR_VALOR,
  "caixa:suprimento": POR_VALOR,
  "cardapio:preco-alterar": POR_PERCENTUAL,
  "comanda:brinde": POR_VALOR,
  "comanda:cortesia": POR_VALOR,
  "comanda:desconto": POR_PERCENTUAL,
  "pagamento:estornar": POR_VALOR,
};

export function camposDeLimite(permissao: string): readonly Limite[] {
  return LIMITES[permissao] ?? [];
}

export function erroDoPercentual(texto: string): string | undefined {
  return texto === "" || (/^\d{1,3}([.,]\d{0,2})?$/.test(texto) && Number(texto.replace(",", ".")) <= 100)
    ? undefined
    : "Use um número de 0 a 100.";
}

/** One permission as the screen edits it: the box, the percent as typed and the amounts as digits of cents ("" is no limit). */
export interface Edicao {
  conceder: boolean;
  percentual: string;
  valor: string;
  teto: string;
}

/** The changes not saved yet, by permission; a permission that is not here stays as the server has it. */
export type Rascunho = Readonly<Record<string, Edicao>>;

const texto = (v: number | string | null) => (v === null ? "" : String(v));

/** The saved state of a permission in the profile's OWN rules: granted when something allows it and nothing blocks the whole organization; the limits are those of the organization-wide allow in force. */
export function edicaoDe(regras: readonly Regra[], permissao: string): Edicao {
  const dela = regras.filter((r) => r.permissao === permissao);
  const permite = dela.filter((r) => !nega(r));
  const geral = permite.filter(daOrganizacao);
  const vigente = geral.find(semLimite) ?? geral[0];
  return {
    conceder: permite.length > 0 && !dela.some((r) => nega(r) && daOrganizacao(r)),
    percentual: texto(vigente?.maxPercentual ?? null).replace(".", ","),
    valor: texto(vigente?.maxValorCentavos ?? null),
    teto: texto(vigente?.tetoDiarioCentavos ?? null),
  };
}

const dinheiro = (digitos: string) => formatBRL(centsFromDigits(digitos));

/** The limits in words, for who reads without editing ("" when there is none). */
export function textoDosLimites({ percentual, valor, teto }: Edicao): string {
  return [
    percentual && `até ${percentual}%`,
    valor && `até ${dinheiro(valor)} por vez`,
    teto && `teto de ${dinheiro(teto)} por dia`,
  ]
    .filter(Boolean)
    .join(" · ");
}

/** The draft after one change; a permission back to its saved state leaves the draft. */
export function alterar(
  rascunho: Rascunho,
  regras: readonly Regra[],
  permissao: string,
  mudanca: Partial<Edicao>,
): Rascunho {
  const salvo = edicaoDe(regras, permissao);
  const novo = { ...(rascunho[permissao] ?? salvo), ...mudanca };
  const igual =
    novo.conceder === salvo.conceder &&
    (!novo.conceder ||
      (novo.percentual === salvo.percentual && novo.valor === salvo.valor && novo.teto === salvo.teto));
  const { [permissao]: _antes, ...resto } = rascunho;
  return igual ? resto : { ...resto, [permissao]: novo };
}

const numero = (digitado: string) => (digitado === "" ? null : Number(digitado.replace(",", ".")));

/**
 * The whole rule list to save (the API replaces the profile's own rules). A permission outside the draft goes back exactly as read. Ticked: its organization-wide rules become one allow with the typed limits, rules of
 * one unit stay. Cleared: every allow goes, blocks stay. Rules of permissions the catalog lacks are dropped (inert, and the server would refuse the save).
 */
export function aplicar(regras: readonly Regra[], rascunho: Rascunho, catalogo: readonly string[]): Regra[] {
  const mantidas = regras.filter((r) => {
    const edicao = rascunho[r.permissao ?? ""];
    const fica = edicao === undefined || (edicao.conceder ? !daOrganizacao(r) : nega(r));
    return fica && catalogo.includes(r.permissao ?? "");
  });
  const novas = Object.entries(rascunho)
    .filter(([, edicao]) => edicao.conceder)
    .map(([permissao, edicao]) => {
      const campos = camposDeLimite(permissao);
      const limite = (campo: Limite) => (campos.includes(campo) ? numero(edicao[campo]) : null);
      return {
        efeito: "allow",
        permissao,
        unidadeDaRegraId: null,
        maxPercentual: limite("percentual"),
        maxValorCentavos: limite("valor"),
        tetoDiarioCentavos: limite("teto"),
      };
    });
  return [...mantidas, ...novas];
}

export interface LinhaDaMatriz {
  chave: string;
  rotulo: string;
}

export interface GrupoDaMatriz {
  grupo: string;
  linhas: LinhaDaMatriz[];
}

const semAcento = (texto: string) =>
  texto
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase();

const areaDe = (chave: string) => {
  const recurso = chave.split(":")[0] ?? "";
  return AREAS.find(([, recursos]) => recursos.includes(recurso))?.[0] ?? "Outras";
};

/** The rows of the screen: the server's catalog, by area, filtered by name or key. */
export function agruparPermissoes(permissoes: readonly string[], busca: string): GrupoDaMatriz[] {
  const procurado = semAcento(busca.trim());
  const linhas = permissoes
    .map((chave) => ({ chave, rotulo: ROTULOS[chave] ?? chave }))
    .filter((l) => semAcento(`${l.rotulo} ${l.chave}`).includes(procurado));
  return [...AREAS.map(([area]) => area), "Outras"]
    .map((grupo) => ({ grupo, linhas: linhas.filter((l) => areaDe(l.chave) === grupo) }))
    .filter((g) => g.linhas.length > 0);
}

/** A read-only column comes named by its key; it is only capitalized, never compared. */
export function nomeDoPerfil(coluna: { nome: string; editavel: boolean; id?: string | null }): string {
  // A locked custom profile is not editable either, but its name is the owner's: only factory profiles (no id) are capitalised.
  return coluna.editavel || (coluna.id ?? null) !== null
    ? coluna.nome
    : coluna.nome.charAt(0).toUpperCase() + coluna.nome.slice(1);
}
