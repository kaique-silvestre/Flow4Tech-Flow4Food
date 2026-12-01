import { Button, formatBRL, Notice, SectionCard, Skeleton, Tag } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useEffect } from "react";
import { useAgora } from "../comandas/agora";
import { useComandas } from "../comandas/consultas";
import { useConta } from "../comandas/dadosDaComanda";
import { type Comanda, nomeExibido, tempoDecorrido } from "../comandas/tipos";
import { usePermissoes } from "../sessao/permissoes";

/** More than this and the rest is read on the comandas screen (each line asks the server for its bill). */
const LIMITE = 8;

/** The same pace as the list of comandas. A refund does not change the version of a comanda, so the version alone would miss it. */
const RELER_A_CADA_MS = 15_000;

/** The comandas whose bill was requested, the longest wait first. */
export function useEsperandoOCaixa(enabled: boolean) {
  const consulta = useComandas(enabled);
  const lista = (consulta.data ?? [])
    .filter((c) => c.contaPedidaEm !== null)
    .sort((a, b) => (a.contaPedidaEm ?? "").localeCompare(b.contaPedidaEm ?? ""));
  return { consulta, lista };
}

function Linha({ comanda, receber, agora }: { comanda: Comanda; receber: boolean; agora: number }) {
  // The balance comes from the server's bill (service fee, discounts and what was already paid): no money is added up here.
  // No stream of the comanda reaches this screen: the bill is read again when the list shows a newer version, and on a timer.
  const conta = useConta(comanda.id, true, RELER_A_CADA_MS);
  const { refetch } = conta;
  const versaoLida = conta.data?.versao;
  useEffect(() => {
    if (versaoLida !== undefined && versaoLida < comanda.versao) {
      void refetch();
    }
  }, [versaoLida, comanda.versao, refetch]);
  const ha = tempoDecorrido(comanda.abertaEm, agora);
  return (
    <li>
      <Link
        to="/salao/comanda/$comandaId"
        params={{ comandaId: comanda.id }}
        search={{}}
        state={receber ? { fecharConta: true } : {}}
      >
        <span>
          <Tag>{comanda.numeroTexto}</Tag> <b>{nomeExibido(comanda)}</b>
          <small>
            {comanda.garcomNome ? `${comanda.garcomNome} · ` : ""}
            {ha === "agora" ? "aberta agora" : `aberta ${ha}`}
          </small>
        </span>
        <span className="f4-num">
          {conta.data ? formatBRL(conta.data.saldoCentavos) : conta.isError ? "Valor indisponível" : "…"}
        </span>
      </Link>
    </li>
  );
}

/** "Comandas esperando o caixa": what is about to be received. Receiving itself happens in the comanda. */
export function ComandasEsperando() {
  const permissoes = usePermissoes();
  const agora = useAgora();
  const { consulta, lista } = useEsperandoOCaixa(true);
  const receber = permissoes.pode("comanda:fechar") && permissoes.pode("comanda:receber-pagamento");
  const primeira = lista.length === 1 ? lista[0] : undefined;
  return (
    <SectionCard title="Comandas esperando o caixa" description="Com a conta pedida. O valor é o que falta receber.">
      {consulta.isPending ? (
        <Skeleton rows={2} label="Carregando as comandas" />
      ) : consulta.isError && consulta.data === undefined ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar as comandas.
        </Notice>
      ) : lista.length === 0 ? (
        <p className="caixa-vazio">Nenhuma comanda esperando pagamento.</p>
      ) : (
        <ul className="caixa-esperando">
          {lista.slice(0, LIMITE).map((c) => (
            <Linha key={c.id} comanda={c} receber={receber} agora={agora} />
          ))}
        </ul>
      )}
      {lista.length > LIMITE ? <p className="caixa-vazio">E mais {lista.length - LIMITE} em Comandas.</p> : null}
      <div className="caixa-botoes">
        {primeira && receber ? (
          <Link
            to="/salao/comanda/$comandaId"
            params={{ comandaId: primeira.id }}
            search={{}}
            state={{ fecharConta: true }}
            className="f4-btn"
            data-variant="primary"
            data-size="sm"
          >
            Registrar recebimento
          </Link>
        ) : null}
        <Link to="/salao" search={{}} className="f4-btn" data-variant="secondary" data-size="sm">
          Abrir Comandas
        </Link>
      </div>
    </SectionCard>
  );
}
