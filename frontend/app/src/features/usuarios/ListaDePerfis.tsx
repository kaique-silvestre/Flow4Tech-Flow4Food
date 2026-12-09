import { Avatar, Tag, ToneBadge } from "@flow4tech/design-system";
import { perfilBloqueado, perfilInativo } from "./logica";
import { type Coluna, type Matriz, nomeDoPerfil, permitida, situacaoNoPerfil } from "./matriz";

export interface PropsDaLista {
  matriz: Matriz;
  escolhida: Coluna;
  /** How many people hold a profile; `undefined` while the people are not known. */
  pessoas: (perfilId: string) => number | undefined;
  /** How many permissions of its model a profile lacks (0 when none or not known). */
  novas?: (perfilId: string) => number;
  onEscolher: (chave: string) => void;
}

export const textoDePessoas = (n: number) => (n === 1 ? "1 pessoa" : `${n} pessoas`);

/** The profiles, one card each (prototype "Por perfil"): who it is, how many use it and how much it allows. A narrow screen keeps the names only. */
export function ListaDePerfis({ matriz, escolhida, pessoas, novas, onEscolher }: PropsDaLista) {
  return (
    <div className="f4-section pessoa-marcas perfis-lista" role="group" aria-label="Perfis">
      {matriz.perfis.map((c) => {
        const nome = nomeDoPerfil(c);
        // A built-in profile has no id: nobody is assigned to it from this app.
        const usam = c.id === null ? undefined : pessoas(c.id);
        const faltam = c.id === null ? 0 : (novas?.(c.id) ?? 0);
        const permissoes = matriz.permissoes.filter((p) =>
          permitida(situacaoNoPerfil(c, matriz.perfis, p).estado),
        ).length;
        return (
          <button
            key={c.chave}
            type="button"
            className="perfis-cartao"
            aria-pressed={c === escolhida}
            onClick={() => onEscolher(c.chave)}
          >
            <Avatar name={nome} />
            <span className="pessoa-corpo">
              <b>{nome}</b>
              <small className="pessoa-meta">
                {usam === undefined ? "" : `${textoDePessoas(usam)} · `}
                {permissoes === 1 ? "1 permissão" : `${permissoes} permissões`}
              </small>
              {faltam > 0 ? (
                <small className="pessoa-meta">
                  {faltam === 1 ? "1 permissão nova do modelo" : `${faltam} permissões novas do modelo`}
                </small>
              ) : null}
              {/* The words about the profile sit under its name, so the name keeps the width of the card. */}
              {c.id !== null || perfilBloqueado(c) || perfilInativo(c) ? (
                <span className="pessoa-marcas perfis-estados">
                  {c.id !== null ? <Tag>Personalizado</Tag> : null}
                  {perfilBloqueado(c) ? <ToneBadge tone="warning">Bloqueado</ToneBadge> : null}
                  {perfilInativo(c) ? <ToneBadge tone="neutral">Inativo</ToneBadge> : null}
                </span>
              ) : null}
            </span>
          </button>
        );
      })}
    </div>
  );
}
