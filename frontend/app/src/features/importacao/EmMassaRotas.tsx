import { Notice } from "@flow4tech/design-system";
import { getRouteApi, Link } from "@tanstack/react-router";
import { TituloDaTela } from "../pagina/titulo";
import { ImportarEmMassaPage } from "./ImportarCadastrosPage";
import { ehTipoEmMassa, TIPOS_EM_MASSA } from "./importacao";
import { CONFIGURACOES } from "./tipos";

const ROTAS_EM_MASSA = getRouteApi("/app/gestao/importar/$tipo");

/** The route of one bulk kind: validates the path segment and the optional `?execucao=` of the notice. */
export function ImportarEmMassaRota() {
  const { tipo } = ROTAS_EM_MASSA.useParams();
  const { execucao } = ROTAS_EM_MASSA.useSearch();
  if (!ehTipoEmMassa(tipo)) {
    return <Notice tone="error">Esta importação não existe.</Notice>;
  }

  return <ImportarEmMassaPage tipo={tipo} {...(execucao ? { execucaoId: execucao } : {})} />;
}

/** The list of the imports of the bulk engine, behind the "Importação" menu entry. */
export function ImportacaoHubPage() {
  return (
    <section className="cdp" aria-labelledby="imp-hub">
      <TituloDaTela titleId="imp-hub" title="Importação" subtitle="Traga cadastros do sistema antigo por planilha." />
      <ul className="imc-hub">
        {TIPOS_EM_MASSA.map((t) => (
          <li key={t}>
            <Link to="/gestao/importar/$tipo" params={{ tipo: t }} className="f4-btn" data-variant="secondary">
              {CONFIGURACOES[t].titulo}
            </Link>
          </li>
        ))}
      </ul>
    </section>
  );
}
