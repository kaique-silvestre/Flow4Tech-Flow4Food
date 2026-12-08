import { type Column, DataTable, formatBRL, Menu, StatusBadge } from "@flow4tech/design-system";
import { Link, useParams } from "@tanstack/react-router";
import { minutosAberta } from "../lista";
import { type Comanda, nomeExibido } from "../tipos";
import { useAbrirComanda, useAcoesDaComanda } from "./acoes";
import type { ItensPorComanda } from "./itens";
import { type Coluna, duracaoNaWeb, emAlerta, hora, type OrdemDaTabela } from "./regras";

interface Props {
  comandas: readonly Comanda[];
  agora: number;
  itens: ItensPorComanda;
  ordem: OrdemDaTabela;
  onOrdenar: (coluna: Coluna) => void;
  onEstornar: ((comanda: Comanda) => void) | undefined;
}

/** The same comandas in columns (prototype `#m=web&view=table`): headings that sort, a row that opens (click, Enter or Space) and its menu. */
export function Tabela({ comandas, agora, itens, ordem, onOrdenar, onEstornar }: Props) {
  const abrir = useAbrirComanda();
  const acoesDe = useAcoesDaComanda(onEstornar);
  const aberta = useParams({ strict: false }).comandaId;
  const colunas: (Column<Comanda> & { key: Coluna | "acoes" })[] = [
    {
      key: "numero",
      className: "cw-col-numero",
      header: "Nº",
      sortable: true,
      cell: (c) => <span className="cw-num f4-num">{c.numeroTexto}</span>,
    },
    {
      key: "status",
      className: "cw-col-status",
      header: "Status",
      sortable: true,
      cell: (c) => <StatusBadge status={c.contaPedidaEm === null ? "aberta" : "aguardando-pagamento"} />,
    },
    {
      key: "comanda",
      className: "cw-col-comanda",
      header: "Comanda",
      sortable: true,
      cell: (c) => (
        // The row is the keyboard stop; the link names it and opens it for the pointer.
        <Link
          to="/salao/comanda/$comandaId"
          params={{ comandaId: c.id }}
          search
          className="cw-tabela-nome"
          tabIndex={-1}
        >
          {nomeExibido(c)}
          <span className="f4-visually-hidden"> {c.numeroTexto}</span>
        </Link>
      ),
    },
    { key: "garcom", className: "cw-col-garcom", header: "Garçom", sortable: true, cell: (c) => c.garcomNome ?? "" },
    {
      key: "abertura",
      className: "cw-col-abertura",
      header: "Abertura",
      sortable: true,
      cell: (c) => <span className="f4-num">{hora(c.abertaEm)}</span>,
    },
    {
      key: "tempo",
      header: "Tempo",
      sortable: true,
      cell: (c) => {
        const alerta = emAlerta(c, agora);
        return (
          <span className="cw-tempo f4-num" data-alerta={alerta || undefined}>
            {duracaoNaWeb(minutosAberta(c, agora))}
            {alerta ? <span className="f4-visually-hidden">, em alerta</span> : null}
          </span>
        );
      },
    },
    {
      key: "itens",
      className: "cw-col-itens",
      header: "Itens",
      sortable: true,
      align: "end",
      cell: (c) => <span className="f4-num">{itens.get(c.id)?.quantidade ?? ""}</span>,
    },
    {
      key: "total",
      header: "Total",
      sortable: true,
      align: "end",
      cell: (c) => <strong className="f4-num">{c.consumoCentavos === null ? "" : formatBRL(c.consumoCentavos)}</strong>,
    },
    {
      key: "acoes",
      header: <span className="f4-visually-hidden">Ações</span>,
      align: "end",
      cell: (c) => <Menu label={`Ações da comanda ${c.numeroTexto}`} items={acoesDe(c)} />,
    },
  ];
  return (
    <div className="cw-tabela">
      <DataTable
        caption="Comandas abertas"
        columns={colunas}
        rows={comandas}
        rowKey={(c) => c.id}
        sort={ordem}
        onSort={(coluna) => onOrdenar(coluna as Coluna)}
        onRowClick={abrir}
        rowState={(c) => (c.id === aberta ? "selected" : undefined)}
      />
    </div>
  );
}
