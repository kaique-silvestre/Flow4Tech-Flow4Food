import { Button, formatBRL, Notice, Skeleton, ToneBadge } from "@flow4tech/design-system";
import { useState } from "react";
import type { Permissoes } from "../sessao/permissoes";
import { type Cliente, Recusado } from "./consultas";
import { type ContaDeFiado, useContaDeFiado } from "./consultasDoCredito";
import { contaEmUso, LIMITE_DO_EXTRATO, linhaDoExtrato, situacaoDoFiado } from "./credito";
import { FalhaDoCredito } from "./DialogoDeCredito";
import { LimiteDialogo, ReceberDialogo } from "./DialogosDoFiado";

function Extrato({ lancamentos }: { lancamentos: ContaDeFiado["lancamentos"] }) {
  return (
    <>
      <h3 className="agenda-subtitulo">Extrato do fiado</h3>
      {lancamentos.length === 0 ? <p className="agenda-nota">Sem lançamentos ainda.</p> : null}
      <ul className="agenda-lista" aria-label="Extrato do fiado">
        {lancamentos.map((l) => {
          const { titulo, valor, detalhe } = linhaDoExtrato(l);
          return (
            <li key={l.id} className="agenda-excecao">
              <b>{titulo}</b>
              <span className="f4-num">{valor}</span>
              <span className="agenda-nota clientes-detalhe f4-num">{detalhe}</span>
            </li>
          );
        })}
      </ul>
      {lancamentos.length === LIMITE_DO_EXTRATO ? (
        <p className="agenda-nota">Mostrando os {LIMITE_DO_EXTRATO} lançamentos mais recentes.</p>
      ) : null}
    </>
  );
}

/**
 * The store credit of one customer (prototype ficha, `ktab=fiado`): limit, debt, what is still available, the receipt of the debt and the statement. Without a consent in force nothing new is sold and the
 * limit only goes down; the debt is still received (ADR-021).
 */
export function FiadoDoCliente({
  cliente,
  vigente,
  permissoes,
}: {
  cliente: Cliente;
  vigente: boolean;
  permissoes: Permissoes;
}) {
  const consulta = useContaDeFiado(cliente.id);
  const [janela, setJanela] = useState<"limite" | "receber" | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const abrir = (qual: "limite" | "receber") => {
    setAviso(null);
    setJanela(qual);
  };
  const concluir = (texto: string) => {
    setAviso(texto);
    setJanela(null);
  };

  const conta = consulta.error instanceof Recusado ? undefined : consulta.data;
  const limite = Number(conta?.limiteCentavos ?? 0);
  const divida = Number(conta?.dividaCentavos ?? 0);
  const emUso = conta
    ? contaEmUso({ limiteCentavos: limite, dividaCentavos: divida, lancamentos: conta.lancamentos })
    : false;
  const situacao = situacaoDoFiado({ limiteCentavos: limite, dividaCentavos: divida });
  const define = permissoes.pode("fiado:definir-limite");
  const recebe = divida > 0 && permissoes.pode("fiado:receber") && permissoes.pode("pagamento:ver");
  return (
    <div className="agenda-form">
      {aviso ? <Notice tone="info">{aviso}</Notice> : null}
      {consulta.error ? (
        <FalhaDoCredito
          erro={consulta.error}
          texto="Não foi possível carregar o fiado."
          onTentar={() => void consulta.refetch()}
        />
      ) : null}
      {consulta.isPending ? <Skeleton label="Carregando o fiado" /> : null}
      {conta && !emUso ? (
        <>
          <h3 className="agenda-subtitulo">Fiado não liberado</h3>
          <p className="agenda-nota">Este cliente paga na hora. Para vender fiado, é preciso definir um limite.</p>
          {define && vigente ? (
            <div className="agenda-acoes">
              <Button onClick={() => abrir("limite")}>Liberar fiado</Button>
            </div>
          ) : (
            <p className="agenda-nota">
              {vigente ? "Seu perfil não libera fiado." : "Sem consentimento vigente, o cliente não compra fiado."}
            </p>
          )}
        </>
      ) : null}
      {conta && emUso ? (
        <>
          <div role="group" aria-label="Saldo do fiado">
            <dl className="caixa-valores">
              <div>
                <dt>Limite</dt>
                <dd className="f4-num">{formatBRL(limite)}</dd>
              </div>
              <div>
                <dt>Em aberto</dt>
                <dd className="f4-num">{formatBRL(divida)}</dd>
              </div>
              <div>
                <dt>Disponível</dt>
                <dd className="f4-num">{formatBRL(Number(conta.disponivelCentavos))}</dd>
              </div>
            </dl>
          </div>
          <p>
            <ToneBadge tone={situacao.tom}>{situacao.texto}</ToneBadge>
          </p>
          {divida > limite ? (
            <Notice tone="warning">A dívida passou do limite. Novas vendas fiadas ficam bloqueadas.</Notice>
          ) : null}
          {vigente ? null : (
            <p className="agenda-nota">
              Sem consentimento vigente: não há venda fiada nova nem aumento de limite. A dívida ainda pode ser
              recebida.
            </p>
          )}
          {recebe || define ? (
            <div className="agenda-acoes">
              {recebe ? <Button onClick={() => abrir("receber")}>Receber pagamento</Button> : null}
              {define ? (
                <Button variant="secondary" onClick={() => abrir("limite")}>
                  Alterar limite
                </Button>
              ) : null}
            </div>
          ) : null}
          <Extrato lancamentos={conta.lancamentos} />
        </>
      ) : null}
      {conta && janela === "limite" ? (
        <LimiteDialogo
          clienteId={cliente.id}
          nome={cliente.nome}
          limiteCentavos={limite}
          dividaCentavos={divida}
          liberando={!emUso}
          onFechar={() => setJanela(null)}
          onSalvo={concluir}
        />
      ) : null}
      {conta && janela === "receber" ? (
        <ReceberDialogo
          clienteId={cliente.id}
          nome={cliente.nome}
          dividaCentavos={divida}
          onFechar={() => setJanela(null)}
          onRecebido={concluir}
        />
      ) : null}
    </div>
  );
}
