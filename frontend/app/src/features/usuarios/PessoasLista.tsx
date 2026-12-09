import { Avatar, Tag, ToneBadge } from "@flow4tech/design-system";
import { nomesDasUnidades, nomesDosPerfis, type Perfil, type Pessoa, textoDoAcesso } from "./logica";

export interface PropsDasPessoas {
  pessoas: readonly Pessoa[];
  perfis: readonly Perfil[];
  unidades: ReadonlyMap<string, string>;
  /** The signed-in account, to mark it ("Você"). */
  eu: string | null;
  /** Absent for who cannot assign profiles: the rows are plain text. */
  onAbrir: ((id: string) => void) | undefined;
}

export function Marcas({ pessoa, eu }: { pessoa: Pessoa; eu: string | null }) {
  return (
    <>
      {pessoa.dono ? <Tag>Dono</Tag> : null}
      {pessoa.id === eu ? <Tag tone="accent">Você</Tag> : null}
    </>
  );
}

/** The phone: one row per person, with the unit, the profile and what needs attention. */
export function PessoasLista({ pessoas, perfis, unidades, eu, onAbrir }: PropsDasPessoas) {
  return (
    <ul className="f4-log" aria-label="Pessoas">
      {pessoas.map((p) => {
        const dela = nomesDosPerfis(p, perfis);
        const lugares = nomesDasUnidades(p, unidades);
        const conteudo = (
          <>
            <Avatar name={p.nome} size="md" />
            <span className="pessoa-corpo">
              <span className="pessoa-marcas">
                <strong>{p.nome}</strong> <Marcas pessoa={p} eu={eu} />
              </span>
              <span className="pessoa-meta">
                {[p.usuario, lugares.length > 0 ? lugares.join(", ") : "Sem unidade"].filter(Boolean).join(" · ")}
              </span>
              <span className="pessoa-meta">{textoDoAcesso(p)}</span>
              <span className="pessoa-marcas">
                {dela.length > 0 ? <span className="pessoa-meta">{dela.join(", ")}</span> : null}
                {dela.length === 0 && !p.dono ? <ToneBadge tone="warning">Sem perfil</ToneBadge> : null}
                {p.ativa ? null : <ToneBadge tone="neutral">Inativa</ToneBadge>}
              </span>
            </span>
          </>
        );
        return (
          <li key={p.id}>
            {onAbrir ? (
              <button type="button" className="pessoa-linha" onClick={() => onAbrir(p.id)}>
                {conteudo}
                <span className="pessoa-meta pessoa-seta" aria-hidden="true">
                  ›
                </span>
              </button>
            ) : (
              <div className="pessoa-linha">{conteudo}</div>
            )}
          </li>
        );
      })}
    </ul>
  );
}
