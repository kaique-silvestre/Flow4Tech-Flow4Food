import type { components } from "@flow4tech/api-client";
import {
  Button,
  type Column,
  DataTable,
  EmptyState,
  formatBRL,
  Notice,
  SectionCard,
  Skeleton,
  TextField,
} from "@flow4tech/design-system";
import { useState } from "react";
import { useComparativo } from "./dadosLongos";

type Unidade = components["schemas"]["UnidadeNoComparativo"];
const dinheiro = (c: number | string) => formatBRL(Number(c));

/** The sales of every unit side by side for a period (up to a year). */
export function AbaUnidades() {
  const [de, setDe] = useState("");
  const [ate, setAte] = useState("");
  const [pedido, setPedido] = useState<{ de: string; ate: string } | null>(null);
  const q = useComparativo(pedido?.de ?? "", pedido?.ate ?? "", pedido !== null);
  const colunas: Column<Unidade>[] = [
    { key: "nome", header: "Unidade", cell: (u) => u.nome },
    {
      key: "comandas",
      header: "Comandas",
      align: "end",
      cell: (u) => <span className="f4-num">{Number(u.comandasFechadas)}</span>,
    },
    {
      key: "liquida",
      header: "Vendas líquidas",
      align: "end",
      cell: (u) => <span className="f4-num">{dinheiro(u.receitaLiquidaCentavos)}</span>,
    },
    {
      key: "ticket",
      header: "Ticket médio",
      align: "end",
      cell: (u) => (
        <span className="f4-num">{u.ticketMedioCentavos === null ? "—" : dinheiro(u.ticketMedioCentavos)}</span>
      ),
    },
  ];
  return (
    <>
      <form
        className="relatorios-dia"
        onSubmit={(e) => {
          e.preventDefault();
          setPedido({ de, ate });
        }}
      >
        <TextField label="De" type="date" lang="pt-BR" value={de} onChange={(e) => setDe(e.target.value)} />
        <TextField label="Até" type="date" lang="pt-BR" value={ate} onChange={(e) => setAte(e.target.value)} />
        <Button type="submit" disabled={de === "" || ate === "" || de > ate}>
          Comparar
        </Button>
      </form>
      {q.isPending && pedido ? <Skeleton /> : null}
      {q.isError ? <Notice tone="error">Não foi possível comparar. O período vai até 366 dias.</Notice> : null}
      {q.data ? (
        <SectionCard title="Unidades lado a lado">
          <DataTable
            caption="Comparativo de unidades"
            columns={colunas}
            rows={q.data.unidades}
            rowKey={(u) => u.unidadeId}
          />
        </SectionCard>
      ) : null}
      {pedido === null ? (
        <EmptyState title="Escolha o período.">Compara as vendas de todas as unidades.</EmptyState>
      ) : null}
    </>
  );
}
