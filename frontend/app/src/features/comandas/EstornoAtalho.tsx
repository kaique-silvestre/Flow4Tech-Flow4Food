import { BottomSheet, Button, formatBRL, Notice, SearchField, Skeleton } from "@flow4tech/design-system";
import { useState } from "react";
import { useOnline } from "../fila/conexao";
import { useComandas } from "./consultas";
import { EstornoSheet } from "./EstornoSheet";
import { ESTORNO_SEM_CONEXAO } from "./estorno";
import "./movimento.css";
import { type Comanda, combinaBusca, nomeExibido } from "./tipos";

interface DaComandaProps {
  comanda: Comanda;
  onFechar: () => void;
  /** A refund was written: the sentence the screen shows. */
  onEstornado: (aviso: string) => void;
}

/** The refund window (F4-0146) opened away from the comanda screen: it names the comanda and is a centered window on the computer. */
export function EstornoDaComanda({ comanda, onFechar, onEstornado }: DaComandaProps) {
  const online = useOnline();
  return (
    <EstornoSheet
      open
      janela
      onOpenChange={(aberta) => !aberta && onFechar()}
      comandaId={comanda.id}
      comanda={`${nomeExibido(comanda)}, ${comanda.numeroTexto}`}
      bloqueio={online ? null : ESTORNO_SEM_CONEXAO}
      onEstornado={() => onEstornado(`Estorno feito na comanda ${comanda.numeroTexto}.`)}
    />
  );
}

/** The caixa has no comanda in hand: pick one of the open ones, then the refund window. Only open comandas can be listed, so a closed one is not offered. */
export function EstornoDoCaixa({ onFechar, onEstornado }: Omit<DaComandaProps, "comanda">) {
  const online = useOnline();
  const comandas = useComandas(true);
  const [busca, setBusca] = useState("");
  const [escolhida, setEscolhida] = useState<Comanda | null>(null);

  if (escolhida) {
    return <EstornoDaComanda comanda={escolhida} onFechar={onFechar} onEstornado={onEstornado} />;
  }

  const lista = (comandas.data ?? []).filter((c) => combinaBusca(c, busca)).sort((a, b) => a.numero - b.numero);
  return (
    <BottomSheet
      open
      janela
      onOpenChange={(aberta) => !aberta && onFechar()}
      title="Estornar de qual comanda?"
      description="Aparecem só as comandas abertas. Uma comanda já fechada não está nesta lista."
      footer={
        <Button variant="secondary" onClick={onFechar}>
          Voltar
        </Button>
      }
    >
      {online ? null : <Notice tone="info">{ESTORNO_SEM_CONEXAO}</Notice>}
      <div className="comandas-busca">
        <SearchField
          label="Buscar comanda"
          placeholder="Número ou nome"
          value={busca}
          onChange={(e) => setBusca(e.target.value)}
        />
      </div>
      {comandas.isPending && online ? <Skeleton rows={3} label="Carregando comandas" /> : null}
      {comandas.isError && comandas.data === undefined ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void comandas.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar as comandas.
        </Notice>
      ) : null}
      {comandas.data && lista.length === 0 ? (
        <p className="comandas-vazio">
          {busca.trim() === "" ? "Nenhuma comanda aberta." : `Nada com “${busca.trim()}”. Tente o número ou o nome.`}
        </p>
      ) : null}
      {lista.length > 0 ? (
        <ul className="menu-lista" aria-label="Comandas abertas">
          {lista.map((c) => (
            <li key={c.id}>
              <button type="button" className="menu-linha mov-linha" onClick={() => setEscolhida(c)}>
                <span className="mov-nome">{nomeExibido(c)}</span>
                <span className="mov-num f4-num">
                  {c.numeroTexto}
                  {c.consumoCentavos === null ? "" : ` · ${formatBRL(c.consumoCentavos)}`}
                </span>
              </button>
            </li>
          ))}
        </ul>
      ) : null}
    </BottomSheet>
  );
}
