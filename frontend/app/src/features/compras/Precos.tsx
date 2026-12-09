import type { components } from "@flow4tech/api-client";
import { EmptyState, formatBRL, LogItem, LogList, Notice, Select, Skeleton } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import type { Insumo } from "../estoque/logica";
import { api } from "../sessao/sessao";
import { data } from "./formatos";

/** What was paid for each received line, by item and/or supplier, newest first (the unit of the session). */
export function Precos({
  fornecedores,
  insumos,
}: {
  fornecedores: readonly components["schemas"]["FornecedorDto"][];
  insumos: readonly Insumo[];
}) {
  const [insumoId, setInsumoId] = useState("");
  const [fornecedorId, setFornecedorId] = useState("");
  const escolheu = insumoId !== "" || fornecedorId !== "";
  const precos = useQuery({
    queryKey: ["compras", "precos", insumoId, fornecedorId],
    enabled: escolheu,
    queryFn: async () => {
      const { data } = await api.GET("/compras/precos", {
        params: { query: { ...(insumoId && { insumoId }), ...(fornecedorId && { fornecedorId }) } },
      });
      if (!data) {
        throw new Error("precos");
      }

      return data;
    },
  });

  return (
    <div className="est-campos">
      <Select label="Insumo" value={insumoId} onChange={(e) => setInsumoId(e.target.value)}>
        <option value="">Todos</option>
        {insumos.map((i) => (
          <option key={i.id} value={i.id}>
            {i.nome}
          </option>
        ))}
      </Select>
      <Select label="Fornecedor" value={fornecedorId} onChange={(e) => setFornecedorId(e.target.value)}>
        <option value="">Todos</option>
        {fornecedores.map((f) => (
          <option key={f.id} value={f.id}>
            {f.nome}
          </option>
        ))}
      </Select>
      {!escolheu ? (
        <EmptyState title="Escolha um insumo ou um fornecedor">O histórico mostra o que foi recebido.</EmptyState>
      ) : precos.isError ? (
        <Notice tone="error">Não foi possível carregar os preços.</Notice>
      ) : !precos.data ? (
        <Skeleton rows={3} label="Carregando os preços" />
      ) : precos.data.length === 0 ? (
        <EmptyState title="Nada recebido ainda">Sem compras recebidas para esta escolha.</EmptyState>
      ) : (
        <LogList label="Histórico de preços">
          {precos.data.map((p, n) => (
            <LogItem
              // The list is read again as a whole, never reordered in place.
              // biome-ignore lint/suspicious/noArrayIndexKey: a purchase may have the same item twice
              key={n}
              title={`${p.insumo} · ${p.fornecedor}`}
              detail={`Compra #${p.numero} · ${data.format(new Date(p.quando))}`}
              end={<span className="f4-num">{`${formatBRL(Number(p.precoCentavos))}/${p.por}`}</span>}
            />
          ))}
        </LogList>
      )}
    </div>
  );
}
