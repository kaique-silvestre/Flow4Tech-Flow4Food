import { Button, LogItem, LogList, Notice } from "@flow4tech/design-system";
import { useState } from "react";
import { api } from "../sessao/sessao";
import { gravar, useImpressao } from "./dados";
import { nomeDaComanda } from "./quadro";

/** The orders still being prepared whose paper nobody confirmed. For every screen of the kitchen: the order is on the queue either way, only the paper is missing. */
export function AlertaDeImpressao() {
  const consulta = useImpressao();
  const [indo, setIndo] = useState<string | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const falhas = consulta.data?.falhas ?? [];

  async function imprimir(pedidoId: string) {
    setIndo(pedidoId);
    setErro(
      await gravar(() => api.POST("/cozinha/pedidos/{pedidoId}/imprimir", { params: { path: { pedidoId } } }), {
        "nao-encontrada": "Este pedido já saiu da fila.",
      }),
    );
    await consulta.refetch();
    setIndo(null);
  }

  if (falhas.length === 0) {
    return null;
  }

  return (
    <div>
      {erro ? <Notice tone="error">{erro}</Notice> : null}
      <Notice
        tone="warning"
        icon="warn"
        title={falhas.length === 1 ? "1 pedido não saiu no papel" : `${falhas.length} pedidos não saíram no papel`}
      >
        O preparo não depende do papel. Confira a impressora e peça de novo.
      </Notice>
      <LogList label="Pedidos que não saíram no papel">
        {falhas.map((f) => (
          <LogItem
            key={f.trabalhoId}
            title={nomeDaComanda(f)}
            detail={[f.pracaNome, f.impressoraNome].filter(Boolean).join(" · ")}
            end={
              <Button
                variant="secondary"
                size="sm"
                aria-label={`Imprimir de novo a comanda ${f.comandaNumero}, ${f.impressoraNome}`}
                loading={indo === f.pedidoId}
                disabled={indo !== null}
                onClick={() => void imprimir(f.pedidoId)}
              >
                Imprimir de novo
              </Button>
            }
          />
        ))}
      </LogList>
    </div>
  );
}
