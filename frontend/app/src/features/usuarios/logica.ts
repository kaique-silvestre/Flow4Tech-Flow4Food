import type { components } from "@flow4tech/api-client";
import { aparelho } from "./acesso";

export type Pessoa = components["schemas"]["ContaDaListaDto"];
export type Perfil = components["schemas"]["PerfilDto"];

/** True when the person on screen is the one signed in: the server refuses a change of one's own profile (403, no reason), so the screen says it BEFORE sending. */
export function ehOProprio(pessoa: Pessoa, contaDaSessao: string | null): boolean {
  return contaDaSessao !== null && pessoa.id === contaDaSessao;
}

/** The profiles of a person by name, in the order of the catalog of profiles; ids the list does not know (a profile removed meanwhile) are left out. */
export function nomesDosPerfis(pessoa: Pessoa, perfis: readonly Perfil[]): string[] {
  return perfis.filter((p) => pessoa.perfilIds.includes(p.id)).map((p) => p.nome);
}

/** The unit names of a person; a unit the caller does not see keeps no name (never an id on screen). */
export function nomesDasUnidades(pessoa: Pessoa, unidades: ReadonlyMap<string, string>): string[] {
  return pessoa.unidadeIds.flatMap((id) => {
    const nome = unidades.get(id);
    return nome ? [nome] : [];
  });
}

/** How many actions a profile allows (rules with effect allow): the sheet shows it so the owner sees the weight of the choice before tapping. */
export function acoesPermitidas(perfil: Perfil): number {
  return perfil.regras.filter((r) => r.efeito === "allow").length;
}

export function textoDeAcoes(n: number): string {
  return n === 1 ? "1 ação permitida" : `${n} ações permitidas`;
}

export interface Filtro {
  busca: string;
  situacao: "todas" | "ativas" | "inativas";
  /** "" is every profile. */
  perfilId: string;
  /** An account with a user name signs in with it (operational); the others have an e-mail. */
  conta: "" | "email" | "usuario";
}

export const SEM_FILTRO: Filtro = { busca: "", situacao: "todas", perfilId: "", conta: "" };

const semAcento = (texto: string) =>
  texto
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase();

/** The people the table shows: a filter of what was read, never a question to the server. */
export function filtrar(pessoas: readonly Pessoa[], { busca, situacao, perfilId, conta }: Filtro): Pessoa[] {
  const procurado = semAcento(busca.trim());
  return pessoas.filter(
    (p) =>
      (situacao === "todas" || p.ativa === (situacao === "ativas")) &&
      (perfilId === "" || p.perfilIds.includes(perfilId)) &&
      (conta === "" || (p.usuario === null) === (conta === "email")) &&
      semAcento(`${p.nome} ${p.usuario ?? ""}`).includes(procurado),
  );
}

const quandoFoi = (iso: string) => new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" });

/** The last time the person signed in and from what device, in words. `null` access is "never signed in", said as such, never an empty cell. */
export function ultimoAcesso(pessoa: Pessoa): { quando: string; aparelho: string | null; ip: string | null } {
  if (!pessoa.ultimoAcessoEm) {
    return { quando: "Nunca entrou", aparelho: null, ip: null };
  }

  return {
    quando: quandoFoi(pessoa.ultimoAcessoEm),
    aparelho: pessoa.ultimoDispositivo ? aparelho(pessoa.ultimoDispositivo) : null,
    ip: pessoa.ultimoIp ?? null,
  };
}

/** A profile deactivated by the owner: it cannot be handed to anybody. A response without the field is an active one. */
export const perfilInativo = (perfil: { ativo?: boolean | undefined }) => perfil.ativo === false;

/** A profile whose rules the owner locked against manual edits. */
export const perfilBloqueado = (perfil: { bloqueado?: boolean | undefined }) => perfil.bloqueado === true;

/** One line for the phone: "Último acesso 27/11/2026 18:30 · Chrome no Android", or "Nunca entrou". */
export function textoDoAcesso(pessoa: Pessoa): string {
  const a = ultimoAcesso(pessoa);
  return pessoa.ultimoAcessoEm ? `Último acesso ${[a.quando, a.aparelho].filter(Boolean).join(" · ")}` : a.quando;
}
