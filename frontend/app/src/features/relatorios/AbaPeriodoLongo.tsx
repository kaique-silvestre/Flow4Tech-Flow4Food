import {
  Button,
  type Column,
  DataTable,
  EmptyState,
  formatBRL,
  Notice,
  SectionCard,
  Skeleton,
  StatCard,
  StatGrid,
  TextField,
} from "@flow4tech/design-system";
import { useState } from "react";
import { OfertaDeRestauracao } from "./ArquivoDosMeses";
import { emAndamento, type Pedido, type Periodo, usePedido, usePedirPeriodo } from "./dadosLongos";
import { dataCurta, rotuloDoMetodo } from "./logica";

const dinheiro = (c: number | string) => formatBRL(Number(c));
type Produto = Periodo["produtos"][number];

function Resultado({ p }: { p: Periodo }) {
  const colunas: Column<Produto>[] = [
    { key: "nome", header: "Produto", cell: (x) => x.produtoNome },
    { key: "qtd", header: "Qtd.", align: "end", cell: (x) => <span className="f4-num">{Number(x.quantidade)}</span> },
    {
      key: "receita",
      header: "Receita",
      align: "end",
      cell: (x) => <span className="f4-num">{dinheiro(x.receitaCentavos)}</span>,
    },
  ];
  return (
    <>
      <StatGrid label={`Período de ${dataCurta(p.de)} a ${dataCurta(p.ate)}`}>
        <StatCard label="Vendas líquidas" value={dinheiro(p.receitaLiquidaCentavos)} />
        <StatCard label="Comandas fechadas" value={Number(p.comandasFechadas)} />
        <StatCard label="Ticket médio" value={p.ticketMedioCentavos === null ? "—" : dinheiro(p.ticketMedioCentavos)} />
        {p.cmvCentavos === null ? null : <StatCard label="CMV" value={dinheiro(p.cmvCentavos)} />}
        {p.despesasCentavos === null ? null : <StatCard label="Despesas" value={dinheiro(p.despesasCentavos)} />}
      </StatGrid>
      <div className="relatorios-duas">
        <SectionCard title="Formas de pagamento">
          <ul className="relatorios-metodos">
            {p.porMetodo.map((m) => (
              <li key={m.metodo} className="relatorios-metodo-linha">
                <span>{rotuloDoMetodo(m.metodo)}</span>
                <b className="f4-num">{dinheiro(Number(m.aplicadoCentavos) - Number(m.estornadoCentavos))}</b>
              </li>
            ))}
          </ul>
        </SectionCard>
        <SectionCard title="Produtos">
          <DataTable caption="Produtos do período" columns={colunas} rows={p.produtos} rowKey={(x) => x.produtoId} />
        </SectionCard>
      </div>
    </>
  );
}

function DoPedido({ pedido }: { pedido: Pedido }) {
  if (pedido.estado === "expirado") {
    return (
      <EmptyState title="Este relatório expirou.">
        Ele fica disponível por 24 horas depois de pronto. Peça o período de novo.
      </EmptyState>
    );
  }

  if (pedido.estado === "falhou") {
    return <Notice tone="error">Não foi possível preparar o relatório. Peça de novo.</Notice>;
  }

  if (emAndamento(pedido.estado)) {
    const pct = Math.min(100, Math.max(0, Number(pedido.progresso)));
    return (
      <SectionCard
        title="Preparando o relatório"
        description={`${dataCurta(pedido.de)} a ${dataCurta(pedido.ate)}. Você recebe um aviso no sino quando ficar pronto.`}
      >
        <div
          className="relatorios-barra"
          role="progressbar"
          aria-label="Progresso do relatório"
          aria-valuemin={0}
          aria-valuemax={100}
          aria-valuenow={pct}
        >
          <div style={{ width: `${pct}%` }} />
        </div>
        <span className="relatorios-nota f4-num">{pct}%</span>
      </SectionCard>
    );
  }

  return pedido.resultado ? <Resultado p={pedido.resultado} /> : null;
}

/** `AAAA-MM` as its first and last day. */
function limitesDoMes(mes: string | undefined): [string, string] {
  if (!mes) {
    return ["", ""];
  }

  const [ano = 0, m = 0] = mes.split("-").map(Number);
  const ultimo = new Date(Date.UTC(ano, m, 0)).getUTCDate();
  return [`${mes}-01`, `${mes}-${String(ultimo).padStart(2, "0")}`];
}

/** Long report: a period up to five years. Short ones answer at once; longer ones are prepared by the server and followed here. */
export function AbaPeriodoLongo({
  pedidoInicial,
  mesInicial,
}: {
  pedidoInicial: string | undefined;
  mesInicial?: string | undefined;
}) {
  const [inicio, fim] = limitesDoMes(mesInicial);
  const [de, setDe] = useState(inicio);
  const [ate, setAte] = useState(fim);
  const [pedidoId, setPedidoId] = useState(pedidoInicial);
  const [direto, setDireto] = useState<Periodo | null>(null);
  const pedir = usePedirPeriodo();
  const pedido = usePedido(pedidoId);
  const valido = de !== "" && ate !== "" && de <= ate;
  // The period on screen: the report that answered, or the one being prepared.
  const mostrado = direto ?? pedido.data;

  async function gerar() {
    setDireto(null);
    const r = await pedir.mutateAsync({ de, ate }).catch(() => ({ recusado: true as const }));
    if ("pedido" in r) {
      setPedidoId(r.pedido.id);
    } else if ("periodo" in r) {
      setPedidoId(undefined);
      setDireto(r.periodo);
    }
  }

  const recusado = pedir.isError || (pedir.data !== undefined && "recusado" in pedir.data);
  return (
    <>
      <form
        className="relatorios-dia"
        onSubmit={(e) => {
          e.preventDefault();
          void gerar();
        }}
      >
        <TextField label="De" type="date" lang="pt-BR" value={de} onChange={(e) => setDe(e.target.value)} />
        <TextField label="Até" type="date" lang="pt-BR" value={ate} onChange={(e) => setAte(e.target.value)} />
        <Button type="submit" disabled={!valido || pedir.isPending}>
          {pedir.isPending ? "Pedindo..." : "Gerar relatório"}
        </Button>
      </form>
      {recusado ? <Notice tone="error">Não foi possível pedir este período (no máximo 5 anos).</Notice> : null}
      {mostrado ? <OfertaDeRestauracao de={mostrado.de} ate={mostrado.ate} /> : null}
      {direto ? <Resultado p={direto} /> : null}
      {pedidoId && pedido.isPending ? <Skeleton /> : null}
      {pedidoId && pedido.isError ? <Notice tone="error">Não foi possível carregar o relatório.</Notice> : null}
      {pedidoId && pedido.data === null ? (
        <EmptyState title="Relatório não encontrado.">Ele pode ter sido pedido por outra pessoa.</EmptyState>
      ) : null}
      {pedido.data ? <DoPedido pedido={pedido.data} /> : null}
      {!direto && !pedidoId ? (
        <EmptyState title="Escolha o período.">Períodos longos são preparados em segundo plano.</EmptyState>
      ) : null}
    </>
  );
}
