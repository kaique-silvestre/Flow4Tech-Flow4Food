import { Button, type Column, DataTable, formatBRL, Pagination, ToneBadge } from "@flow4tech/design-system";
import { useState } from "react";
import { type Conta, dia, emAberto, situacaoDaConta } from "./logica";

const POR_PAGINA = [10, 25, 50] as const;

function Quem({ conta }: { conta: Conta }) {
  const notas = [
    conta.categoria,
    Number(conta.parcelas) > 1 ? `parcela ${conta.parcela}/${conta.parcelas}` : null,
    conta.tipo === "mensal" ? "todo mês" : null,
  ].filter(Boolean);
  return (
    <>
      <strong>{conta.descricao || conta.categoria}</strong>
      <small className="cdp-nota">{notas.join(" · ")}</small>
    </>
  );
}

function Valor({ conta }: { conta: Conta }) {
  const resta = Number(conta.saldoCentavos);
  return (
    <>
      <span className="f4-num">{formatBRL(Number(conta.valorCentavos))}</span>
      {emAberto(conta) && Number(conta.pagoCentavos) > 0 ? (
        <small className="cdp-nota f4-num">resta {formatBRL(resta)}</small>
      ) : null}
    </>
  );
}

/** The bills of the filter, a page at a time: a table on the computer and the tablet, a list on the phone. A row opens the bill; paying is one tap more for who may pay. */
export function ListaDeContas({
  contas,
  celular,
  hoje,
  podePagar,
  onAbrir,
  onPagar,
}: {
  contas: readonly Conta[];
  celular: boolean;
  hoje: string;
  podePagar: boolean;
  onAbrir: (conta: Conta) => void;
  onPagar: (conta: Conta) => void;
}) {
  const [pagina, setPagina] = useState(1);
  const [porPagina, setPorPagina] = useState<number>(POR_PAGINA[0]);
  // A new filter or a payment may shorten the list: the page never points past its end.
  const atual = Math.min(pagina, Math.max(1, Math.ceil(contas.length / porPagina)));
  const visiveis = contas.slice((atual - 1) * porPagina, atual * porPagina);
  const paginacao = (
    <Pagination
      page={atual}
      pageSize={porPagina}
      total={contas.length}
      onPageChange={setPagina}
      pageSizes={POR_PAGINA}
      onPageSizeChange={(n) => {
        setPorPagina(n);
        setPagina(1);
      }}
    />
  );
  const paga = (c: Conta) => podePagar && emAberto(c);

  if (celular) {
    return (
      <>
        <ul className="cdp-lista" aria-label="Contas a pagar">
          {visiveis.map((c) => {
            const situacao = situacaoDaConta(c, hoje);
            return (
              <li key={c.id} className="cdp-linha" data-parado={!emAberto(c) || undefined}>
                <div className="cdp-topo">
                  <span>
                    {c.descricao || c.categoria}
                    <small>{c.categoria}</small>
                  </span>
                  <span className="f4-num">{formatBRL(Number(c.valorCentavos))}</span>
                </div>
                <div>
                  <ToneBadge tone={situacao.tom}>{situacao.texto}</ToneBadge>
                  <small className="cdp-nota">Vence em {dia(c.venceEm)}</small>
                  <span className="cdp-acoes">
                    {paga(c) ? (
                      <Button
                        variant="secondary"
                        size="sm"
                        aria-label={`Pagar ${c.descricao || c.categoria}`}
                        onClick={() => onPagar(c)}
                      >
                        Pagar
                      </Button>
                    ) : null}
                    <Button
                      variant="ghost"
                      size="sm"
                      aria-label={`Abrir ${c.descricao || c.categoria}`}
                      onClick={() => onAbrir(c)}
                    >
                      Abrir
                    </Button>
                  </span>
                </div>
              </li>
            );
          })}
        </ul>
        {paginacao}
      </>
    );
  }

  const colunas: Column<Conta>[] = [
    { key: "conta", header: "Conta", cell: (c) => <Quem conta={c} /> },
    {
      key: "vencimento",
      header: "Vencimento",
      cell: (c) => <span className="f4-num">{dia(c.venceEm)}</span>,
    },
    { key: "valor", header: "Valor", align: "end", cell: (c) => <Valor conta={c} /> },
    {
      key: "situacao",
      header: "Situação",
      cell: (c) => {
        const s = situacaoDaConta(c, hoje);
        return <ToneBadge tone={s.tom}>{s.texto}</ToneBadge>;
      },
    },
    {
      key: "acoes",
      header: <span className="f4-visually-hidden">Ações</span>,
      align: "end",
      cell: (c) => (
        <span className="cdp-acoes fin-acoes">
          {paga(c) ? (
            <Button
              variant="secondary"
              size="sm"
              aria-label={`Pagar ${c.descricao || c.categoria}`}
              onClick={() => onPagar(c)}
            >
              Pagar
            </Button>
          ) : null}
          <Button
            variant="ghost"
            size="sm"
            aria-label={`Abrir ${c.descricao || c.categoria}`}
            onClick={() => onAbrir(c)}
          >
            Abrir
          </Button>
        </span>
      ),
    },
  ];
  return (
    <DataTable
      caption="Contas a pagar"
      columns={colunas}
      rows={visiveis}
      rowKey={(c) => c.id}
      rowState={(c) => (emAberto(c) ? undefined : "off")}
      onRowClick={onAbrir}
      tall
      footer={paginacao}
    />
  );
}
