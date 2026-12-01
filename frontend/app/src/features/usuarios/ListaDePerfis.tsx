import { Avatar, Tag } from "@flow4tech/design-system";
import { type Coluna, type Matriz, nomeDoPerfil, permitida, situacaoNoPerfil } from "./matriz";

export interface PropsDaLista {
  matriz: Matriz;
  escolhida: Coluna;
  /** How many people hold a profile; `undefined` while the people are not known. */
  pessoas: (perfilId: string) => number | undefined;
  onEscolher: (chave: string) => void;
}

export const textoDePessoas = (n: number) => (n === 1 ? "1 pessoa" : `${n} pessoas`);

/** The profiles, one card each (prototype "Por perfil"): who it is, how many use it and how much it allows. A narrow screen keeps the names only. */
export function ListaDePerfis({ matriz, escolhida, pessoas, onEscolher }: PropsDaLista) {
  return (
    <div className="f4-section pessoa-marcas perfis-lista" role="group" aria-label="Perfis">
      {matriz.perfis.map((c) => {
        const nome = nomeDoPerfil(c);
        // A built-in profile has no id: nobody is assigned to it from this app.
        const usam = c.id === null ? undefined : pessoas(c.id);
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
            </span>
            {c.editavel ? <Tag>Personalizado</Tag> : null}
          </button>
        );
      })}
    </div>
  );
}
