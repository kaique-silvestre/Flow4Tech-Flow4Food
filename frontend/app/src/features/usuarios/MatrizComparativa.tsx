import { Toolbar } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import type { ReactNode } from "react";
import { perfilBloqueado, perfilInativo } from "./logica";
import { agruparPermissoes, type Estado, type Matriz, nomeDoPerfil, situacaoNoPerfil } from "./matriz";

/** Symbol and word: the state never depends on color alone. */
const SINAIS: Readonly<Record<Estado, readonly [string, string]>> = {
  concedida: ["●", "concedida"],
  restrita: ["◐", "restrita"],
  bloqueada: ["✕", "bloqueada"],
  nao: ["–", "não concede"],
};

/** Every profile beside every other (prototype "Matriz comparativa"): read only; a profile's name opens its editing. */
export function MatrizComparativa({
  matriz,
  busca,
  campoDeBusca,
}: {
  matriz: Matriz;
  busca: string;
  campoDeBusca: ReactNode;
}) {
  const grupos = agruparPermissoes(matriz.permissoes, busca);

  return (
    <>
      <Toolbar>
        {campoDeBusca}
        <p className="pessoa-meta">
          ● concedida · ◐ restrita (com limite ou só em parte das unidades) · ✕ bloqueada · – não concede
        </p>
      </Toolbar>
      {grupos.length === 0 ? (
        <p className="pessoa-meta">{`Nenhuma permissão com “${busca}”.`}</p>
      ) : (
        <div className="f4-table-card">
          {/* biome-ignore lint/a11y/noNoninteractiveTabindex: a table that scrolls both ways must be reachable by the keyboard to be scrolled. */}
          <section className="f4-table-scroll perfis-rolagem" aria-label="Matriz comparativa" tabIndex={0}>
            <table className="f4-table perfis-matriz">
              <caption className="f4-visually-hidden">Permissões por perfil</caption>
              <thead>
                <tr>
                  <th scope="col">Permissão</th>
                  {matriz.perfis.map((c) => (
                    <th key={c.chave} scope="col" data-align="center">
                      <Link to="/gestao/perfis" search={{ perfil: c.chave }}>
                        {nomeDoPerfil(c)}
                      </Link>
                      {perfilBloqueado(c) || perfilInativo(c) ? (
                        <small className="pessoa-meta">
                          {[perfilBloqueado(c) ? "Bloqueado" : "", perfilInativo(c) ? "Inativo" : ""]
                            .filter(Boolean)
                            .join(" · ")}
                        </small>
                      ) : null}
                    </th>
                  ))}
                </tr>
              </thead>
              {grupos.map((g) => (
                <tbody key={g.grupo}>
                  <tr>
                    <th scope="rowgroup" colSpan={matriz.perfis.length + 1}>
                      {g.grupo}
                    </th>
                  </tr>
                  {g.linhas.map((linha) => (
                    <tr key={linha.chave}>
                      <th scope="row">
                        {linha.rotulo}
                        <code>{linha.chave}</code>
                      </th>
                      {matriz.perfis.map((c) => {
                        const { estado } = situacaoNoPerfil(c, matriz.perfis, linha.chave);
                        const [sinal, palavra] = SINAIS[estado];
                        return (
                          <td key={c.chave} data-align="center">
                            {/* "Does not grant" is the quiet one. */}
                            <span aria-hidden="true" className={estado === "nao" ? "pessoa-meta" : undefined}>
                              {sinal}
                            </span>
                            <span className="f4-visually-hidden">{palavra}</span>
                          </td>
                        );
                      })}
                    </tr>
                  ))}
                </tbody>
              ))}
            </table>
          </section>
        </div>
      )}
    </>
  );
}
