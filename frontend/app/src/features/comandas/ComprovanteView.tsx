import { Button, formatBRL, Notice, Skeleton } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import { useOnline } from "../fila/conexao";
import { useContextoDaSessao } from "../sessao/contexto";
import { VoltarNoCelular } from "./comanda/Estados";
import {
  buscarTexto,
  type Comprovante,
  compartilharTexto,
  falhaDe,
  horaCurta,
  rotuloDoItem,
  type TipoDeComprovante,
  textoDaFalha,
  useComprovante,
} from "./comprovante";
import "./comprovante.css";

/** "14/11/2026 21:05" in the device's zone; empty when the date is not valid. */
function dataEHora(iso: string): string {
  const d = new Date(iso);
  return Number.isNaN(d.getTime()) ? "" : `${d.toLocaleDateString("pt-BR")} ${horaCurta(iso)}`;
}

/**
 * The document as the server wrote it, drawn as the printed slip (prototype `.pre`): company and unit of the session, the lines, the account. Pre-bill and receipt share it; the receipt adds the
 * payments. Never fiscal: the notice from the server is always shown. The paper is white in both themes.
 */
export function CorpoDoComprovante({ c }: { c: Comprovante }) {
  const { conta } = c;
  const casa = useContextoDaSessao();
  const quando = dataEHora(c.fechadaEm ?? c.abertaEm);
  return (
    <div className="comp">
      {casa ? (
        <p className="comp-casa">
          {casa.organizacao}
          <span>{casa.unidade}</span>
        </p>
      ) : null}
      <p>
        {c.tipo === "recibo" ? "COMPROVANTE" : "PRÉ-CONTA"} · {c.identificacao || c.numeroTexto}
      </p>
      {quando ? (
        <p>
          {c.fechadaEm ? "Fechada" : "Aberta"} em {quando}
        </p>
      ) : null}
      {c.segundaVia ? <p className="comp-via">2ª via</p> : null}
      <ul aria-label="Itens">
        {c.itens.map((i, n) => {
          const rotulo = rotuloDoItem(i.tipo);
          const detalhe = [...i.opcoes, i.observacao].filter(Boolean).join(" · ");
          return (
            // biome-ignore lint/suspicious/noArrayIndexKey: the document is read-only and has no item ids.
            <li key={n}>
              <span>{i.quantidade}×</span>
              <span className="comp-item">
                {i.descricao}
                {rotulo ? <span className="comp-rotulo">{rotulo}</span> : null}
                {detalhe ? <span className="comp-detalhe">{detalhe}</span> : null}
              </span>
              <span>{formatBRL(i.totalCentavos)}</span>
            </li>
          );
        })}
      </ul>
      <dl aria-label="Conta">
        <div>
          <dt>Consumo</dt>
          <dd>{formatBRL(conta.consumoCentavos)}</dd>
        </div>
        {conta.descontoCentavos > 0 ? (
          <div>
            <dt>Desconto</dt>
            <dd>−{formatBRL(conta.descontoCentavos)}</dd>
          </div>
        ) : null}
        <div>
          <dt>{conta.taxaServicoRemovida ? "Serviço (removido)" : `Serviço (${conta.taxaServicoPercentual}%)`}</dt>
          <dd>{formatBRL(conta.taxaServicoCentavos)}</dd>
        </div>
        <div className="comp-total">
          <dt>Total</dt>
          <dd>{formatBRL(conta.totalCentavos)}</dd>
        </div>
        {conta.pagoCentavos > 0 ? (
          <div>
            <dt>Pago</dt>
            <dd>{formatBRL(conta.pagoCentavos)}</dd>
          </div>
        ) : null}
        {c.tipo === "pre-conta" || conta.saldoCentavos > 0 ? (
          <div>
            <dt>Falta pagar</dt>
            <dd>{formatBRL(conta.saldoCentavos)}</dd>
          </div>
        ) : null}
      </dl>
      {c.partes && c.partes.length > 0 ? (
        <ul aria-label="Partes da divisão">
          {c.partes.map((p) => (
            <li key={p.numero}>
              <span>Parte {p.numero}</span>
              <span>{formatBRL(p.totalCentavos)}</span>
            </li>
          ))}
        </ul>
      ) : null}
      {c.pagamentos.length > 0 ? (
        <ul aria-label="Pagamentos">
          {c.pagamentos.map((p, n) => (
            // biome-ignore lint/suspicious/noArrayIndexKey: the document is read-only and has no payment ids.
            <li key={n}>
              <span>
                {p.metodoNome}
                {p.clienteNome ? ` · ${p.clienteNome}` : ""}
                {p.gorjetaCentavos > 0 ? ` · gorjeta ${formatBRL(p.gorjetaCentavos)}` : ""}
              </span>
              <span>{formatBRL(p.aplicadoCentavos)}</span>
            </li>
          ))}
        </ul>
      ) : null}
      <p className="comp-aviso">{c.aviso}</p>
    </div>
  );
}

const TITULO: Record<TipoDeComprovante, string> = { "pre-conta": "Pré-conta", recibo: "Recibo" };

/** Share (the phone's sheet, else copy) the server's plain text. Offline it says so and keeps the document on screen. */
export function useCompartilhar(tipo: TipoDeComprovante, comandaId: string) {
  const [ocupado, setOcupado] = useState(false);
  const [aviso, setAviso] = useState<string | undefined>(undefined);
  const [erro, setErro] = useState<string | undefined>(undefined);

  async function compartilhar() {
    setOcupado(true);
    setAviso(undefined);
    setErro(undefined);
    try {
      const texto = await buscarTexto(tipo, comandaId);
      const r = await compartilharTexto(TITULO[tipo], texto);
      if (r === "copiado") {
        setAviso("Texto copiado. Cole onde quiser enviar.");
      } else if (r === "compartilhado") {
        setAviso("Compartilhado.");
      } else if (r === "indisponivel") {
        setErro("Este aparelho não deixou compartilhar nem copiar.");
      }
    } catch (e) {
      setErro(textoDaFalha(falhaDe(e), tipo));
    } finally {
      setOcupado(false);
    }
  }

  return { ocupado, aviso, erro, compartilhar };
}

interface PaginaProps {
  comandaId: string;
  nome: string;
}

/** The receipt of a closed comanda (always a second copy; each read is audited by the server). A page, reached from the closed bill or by link. */
export function ReciboDaComanda({ comandaId, nome }: PaginaProps) {
  const recibo = useComprovante("recibo", comandaId, true);
  const { ocupado, aviso, erro, compartilhar } = useCompartilhar("recibo", comandaId);
  const online = useOnline();

  if (recibo.isPending) {
    return (
      <>
        <VoltarNoCelular />
        <Skeleton rows={4} label="Carregando o recibo" />
      </>
    );
  }

  if (recibo.isError) {
    return (
      <>
        <VoltarNoCelular />
        <Notice
          tone="error"
          action={
            falhaDe(recibo.error) === "rede" || falhaDe(recibo.error) === "outro" ? (
              <Button variant="secondary" onClick={() => void recibo.refetch()}>
                Tentar novamente
              </Button>
            ) : undefined
          }
        >
          {textoDaFalha(falhaDe(recibo.error), "recibo")}
        </Notice>
      </>
    );
  }

  const c = recibo.data;
  return (
    <section className="comp-pagina" aria-labelledby="recibo-titulo">
      <header>
        <h2 id="recibo-titulo">Recibo · {nome === "" ? c.identificacao : nome}</h2>
        <p>
          {c.numeroTexto}
          {c.fechadaEm ? ` · fechada às ${horaCurta(c.fechadaEm)}` : ""}
        </p>
      </header>
      <CorpoDoComprovante c={c} />
      {!online ? <Notice tone="info">Sem conexão. Para compartilhar, espere o sinal voltar.</Notice> : null}
      {aviso ? <p role="status">{aviso}</p> : null}
      {erro ? (
        <p role="alert" className="f4-field-error">
          {erro}
        </p>
      ) : null}
      <div className="comp-acoes">
        <Button loading={ocupado} disabled={!online} onClick={() => void compartilhar()}>
          Compartilhar
        </Button>
        <Link to="/salao" search={true} className="f4-btn comp-voltar" data-variant="secondary">
          Voltar às comandas
        </Link>
      </div>
    </section>
  );
}
