import { Link } from "@tanstack/react-router";
import { agruparPermissoes, type Estado, type Matriz, nomeDoPerfil, situacaoNoPerfil } from "./matriz";
import "../central/central.css";

/** Symbol and word: the state never depends on color alone. */
const SINAIS: Readonly<Record<Estado, readonly [string, string]>> = {
  concedida: ["●", "concedida"],
  restrita: ["◐", "restrita"],
  bloqueada: ["✕", "bloqueada"],
  nao: ["–", "não concede"],
};

/** Every profile beside every other (prototype "Matriz comparativa"): read only; a profile's name opens its editing. */
export function MatrizComparativa({ matriz, busca }: { matriz: Matriz; busca: string }) {
  const grupos = agruparPermissoes(matriz.permissoes, busca);
  if (grupos.length === 0) {
    return <p className="pessoas-lead">{`Nenhuma permissão com “${busca}”.`}</p>;
  }

  return (
    <>
      <p className="pessoas-lead">
        ● concedida · ◐ restrita (com limite ou só em parte das unidades) · ✕ bloqueada · – não concede
      </p>
      {/* biome-ignore lint/a11y/noNoninteractiveTabindex: a table that scrolls both ways must be reachable by the keyboard to be scrolled. */}
      <section className="central-rolagem perfis-rolagem" aria-label="Matriz comparativa" tabIndex={0}>
        <table className="central-tabela perfis-matriz">
          <caption className="f4-visually-hidden">Permissões por perfil</caption>
          <thead>
            <tr>
              <th scope="col">Permissão</th>
              {matriz.perfis.map((c) => (
                <th key={c.chave} scope="col">
                  <Link to="/gestao/perfis" search={{ perfil: c.chave }}>
                    {nomeDoPerfil(c)}
                  </Link>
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
                    <span className="pessoa-corpo">
                      <span>{linha.rotulo}</span>
                      <code className="pessoa-meta">{linha.chave}</code>
                    </span>
                  </th>
                  {matriz.perfis.map((c) => {
                    const [sinal, palavra] = SINAIS[situacaoNoPerfil(c, matriz.perfis, linha.chave).estado];
                    return (
                      <td key={c.chave}>
                        <span aria-hidden="true">{sinal}</span>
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
    </>
  );
}
