import type { components } from "@flow4tech/api-client";
import { formatBRL, LogItem, LogList, SectionCard } from "@flow4tech/design-system";
import { pluralizar, rotuloDoMetodo } from "./logica";

type Legado = components["schemas"]["VendasLegadasDoDiaDto"];
type Linha = components["schemas"]["LinhaLegadaDto"];

const dinheiro = (centavos: number | string) => formatBRL(Number(centavos));

function Visao({
  titulo,
  linhas,
  nome,
  total,
}: {
  titulo: string;
  linhas: readonly Linha[];
  nome: (l: Linha) => string;
  total: number | string;
}) {
  return (
    <section aria-label={titulo} className="relatorios-visao">
      <h3 className="relatorios-visao-titulo">{titulo}</h3>
      {linhas.length === 0 ? (
        <p className="relatorios-nota">Este dia foi importado sem a divisão {titulo.toLowerCase()}.</p>
      ) : (
        <LogList label={`${titulo} do sistema antigo`}>
          {linhas.map((l) => (
            <LogItem
              key={`${l.metodo ?? ""}|${l.referenciaId ?? ""}|${l.nome}`}
              title={nome(l)}
              detail={Number(l.quantidade) > 0 ? pluralizar(Number(l.quantidade), "unidade", "unidades") : undefined}
              end={<b className="f4-num">{dinheiro(l.valorCentavos)}</b>}
            />
          ))}
        </LogList>
      )}
      {linhas.length === 0 ? null : (
        <p className="relatorios-visao-pe">
          <span>Total do dia</span> <b className="f4-num">{dinheiro(total)}</b>
        </p>
      )}
    </section>
  );
}

/** The day that came from the old system: its total, and the three breakdowns of THAT SAME total. They are separate views; this screen never adds one to another. */
export function VendasDoSistemaAntigo({ legado }: { legado: Legado }) {
  return (
    <SectionCard
      title="Dia importado do sistema antigo"
      description="Total resumido, sem comandas nem pagamentos individuais. A lista de comandas abaixo mostra só o que foi lançado no sistema novo."
    >
      <p className="relatorios-legado-total">
        <span>Total do dia</span> <b className="f4-num">{dinheiro(legado.totalCentavos)}</b>
        {legado.comandas === null ? null : (
          <span className="relatorios-nota f4-num">
            {" "}
            · {pluralizar(Number(legado.comandas), "comanda", "comandas")}
          </span>
        )}
      </p>
      <p className="relatorios-nota">
        As três divisões abaixo são três visões do mesmo total do dia: cada uma fecha com ele, e não se somam entre si.
      </p>
      <div className="relatorios-visoes">
        <Visao titulo="Por produto" linhas={legado.porProduto} nome={(l) => l.nome} total={legado.totalCentavos} />
        <Visao
          titulo="Por forma de pagamento"
          linhas={legado.porMetodo}
          total={legado.totalCentavos}
          nome={(l) => (l.metodo ? rotuloDoMetodo(l.metodo) : l.nome)}
        />
        <Visao titulo="Por garçom" linhas={legado.porGarcom} nome={(l) => l.nome} total={legado.totalCentavos} />
      </div>
    </SectionCard>
  );
}
