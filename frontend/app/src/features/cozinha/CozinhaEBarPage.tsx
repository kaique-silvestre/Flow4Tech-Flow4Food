import { Notice, Skeleton, useFaixa } from "@flow4tech/design-system";
import { SEM_PERMISSAO } from "../cardapio/dados";
import { TituloDaTela } from "../pagina/titulo";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { CONFIGURAR_PRACAS, GERENCIAR_IMPRESSORAS } from "./dados";
import { Impressoras } from "./Impressoras";
import { Opcoes } from "./Opcoes";
import { Pracas } from "./Pracas";
import "./cozinha.css";

/**
 * Praças e preparo at /gestao/cozinha-e-bar: the stations, the printers and how the unit works with them, each to who may change it. The options are layered settings, so they show only to who may configure the organization.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=configuracoes&ctab=cozinha.
 */
export function CozinhaEBarPage() {
  const permissoes = usePermissoes();
  const unidade = useContextoDaSessao()?.unidade;
  // The phone header already names the unit under the title.
  const noCelular = useFaixa() === "celular";
  if (!permissoes.carregado) {
    return <Skeleton rows={6} label="Carregando praças e preparo" />;
  }

  const pracas = permissoes.pode(CONFIGURAR_PRACAS);
  const impressoras = permissoes.pode(GERENCIAR_IMPRESSORAS);
  if (!pracas && !impressoras) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  return (
    <section className="coz" aria-labelledby="cozinha-titulo">
      <TituloDaTela
        titleId="cozinha-titulo"
        title={unidade && !noCelular ? `${unidade} · Praças e preparo` : "Praças e preparo"}
        subtitle="Quem prepara o quê, e como o pedido chega lá."
      />
      {pracas ? <Pracas /> : null}
      {impressoras ? <Impressoras /> : null}
      {pracas && permissoes.pode("organizacao:configurar") ? <Opcoes /> : null}
    </section>
  );
}
