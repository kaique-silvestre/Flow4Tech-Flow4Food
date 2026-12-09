import type { Coluna } from "./matriz";

export interface Uso {
  /** People holding the profile; `undefined` while the people are not known. */
  pessoas: number | undefined;
  /** Profiles that follow this one as their model: they lose access too when it goes. */
  seguidores: number;
}

export function usoDoPerfil(coluna: Coluna, colunas: readonly Coluna[], pessoas: number | undefined): Uso {
  const seguidores = colunas.filter(
    (c) => c.acompanhaModelo && c.modelo !== null && (c.modelo === coluna.chave || c.modelo === coluna.id),
  ).length;
  return { pessoas, seguidores };
}

/** The profile is held or followed: the server refuses to delete or deactivate it (409 perfil-em-uso). */
export const emUso = (uso: Uso) => (uso.pessoas ?? 0) > 0 || uso.seguidores > 0;

/** "2 pessoas e 1 perfil usam este perfil" in the plural that is right for each count. */
export function textoDoUso(uso: Uso): string {
  const partes = [
    (uso.pessoas ?? 0) > 0 ? (uso.pessoas === 1 ? "1 pessoa" : `${uso.pessoas} pessoas`) : "",
    uso.seguidores > 0
      ? uso.seguidores === 1
        ? "1 perfil que o acompanha"
        : `${uso.seguidores} perfis que o acompanham`
      : "",
  ].filter(Boolean);
  return partes.join(" e ");
}
