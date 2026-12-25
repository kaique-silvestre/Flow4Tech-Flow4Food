import {
  Button,
  formatBRL,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  Skeleton,
  StatCard,
  StatGrid,
} from "@flow4tech/design-system";
import { useState } from "react";
import type { Permissoes } from "../sessao/permissoes";
import { type Cliente, Recusado } from "./consultas";
import { type ContaDeFiado, useContaDeFiado } from "./consultasDoCredito";
import { contaEmUso, LIMITE_DO_EXTRATO, linhaDoExtrato, situacaoDoFiado } from "./credito";
import { FalhaDoCredito } from "./DialogoDeCredito";
import { LimiteDialogo, PrazoDialogo, ReceberDialogo } from "./DialogosDoFiado";

function Extrato({ lancamentos }: { lancamentos: ContaDeFiado["lancamentos"] }) {
  return (
    <SectionCard title="Extrato do fiado">
      {lancamentos.length === 0 ? <p className="f4-field-hint">Sem lançamentos ainda.</p> : null}
      <LogList label="Extrato do fiado">
        {lancamentos.map((l) => {
          const { titulo, valor, detalhe } = linhaDoExtrato(l);
          return (
            <LogItem
              key={l.id}
              title={
                <span className="f4-num">
                  {titulo} · <span className={l.tipo === "recebimento" ? "cli-pago" : undefined}>{valor}</span>
                </span>
              }
              detail={<span className="f4-num">{detalhe}</span>}
            />
          );
        })}
      </LogList>
      {lancamentos.length === LIMITE_DO_EXTRATO ? (
        <p className="f4-field-hint">Mostrando os {LIMITE_DO_EXTRATO} lançamentos mais recentes.</p>
      ) : null}
    </SectionCard>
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
  const [janela, setJanela] = useState<"limite" | "receber" | "prazo" | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const abrir = (qual: "limite" | "receber" | "prazo") => {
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
  const define = permissoes.pode("fiado:definir-limite");
  const recebe = divida > 0 && permissoes.pode("fiado:receber") && permissoes.pode("pagamento:ver");
  return (
    <div className="cli-pilha">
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
        <SectionCard
          title="Fiado não liberado"
          description="Este cliente paga na hora. Para vender fiado, é preciso definir um limite."
        >
          {define && vigente ? (
            <div className="cli-acoes">
              <Button onClick={() => abrir("limite")}>Liberar fiado</Button>
            </div>
          ) : (
            <p className="f4-field-hint">
              {vigente ? "Seu perfil não libera fiado." : "Sem consentimento vigente, o cliente não compra fiado."}
            </p>
          )}
        </SectionCard>
      ) : null}
      {conta && emUso ? (
        <>
          <StatGrid label="Saldo do fiado">
            <StatCard
              label="Limite"
              value={formatBRL(limite)}
              note={
                define ? (
                  <button type="button" className="cli-link" onClick={() => abrir("limite")}>
                    Alterar limite
                  </button>
                ) : undefined
              }
            />
            <StatCard
              label="Em aberto"
              value={formatBRL(divida)}
              tone={divida > limite ? "warning" : undefined}
              note={situacaoDoFiado({ limiteCentavos: limite, dividaCentavos: divida }).texto}
            />
            <StatCard label="Disponível" value={formatBRL(Number(conta.disponivelCentavos))} />
          </StatGrid>
          {divida > limite ? (
            <Notice tone="warning">A dívida passou do limite. Novas vendas fiadas ficam bloqueadas.</Notice>
          ) : null}
          {vigente ? null : (
            <p className="f4-field-hint">
              Sem consentimento vigente: não há venda fiada nova nem aumento de limite. A dívida ainda pode ser
              recebida.
            </p>
          )}
          <p className="f4-field-hint">
            Prazo para pagar: {conta.prazoDias === null ? "padrão da organização" : `${Number(conta.prazoDias)} dias`}
            {define ? (
              <>
                {" "}
                <button type="button" className="cli-link" onClick={() => abrir("prazo")}>
                  Alterar prazo
                </button>
              </>
            ) : null}
          </p>
          {recebe ? (
            <div className="cli-acoes">
              <Button onClick={() => abrir("receber")}>Receber pagamento</Button>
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
      {conta && janela === "prazo" ? (
        <PrazoDialogo
          clienteId={cliente.id}
          nome={cliente.nome}
          prazoDias={conta.prazoDias === null ? null : Number(conta.prazoDias)}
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
