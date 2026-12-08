import {
  BottomSheet,
  Button,
  formatBRL,
  KeyValue,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  Skeleton,
} from "@flow4tech/design-system";
import { Conferencia, Diferenca } from "./Conferencia";
import "./caixa.css";
import type { Decisao } from "./DecisaoSheet";
import { useDetalheDoTurno } from "./dados";
import { diaEHora, hora } from "./logica";
import { ListaDeMovimentos } from "./Movimentos";
import { situacaoDoTurno } from "./regrasDosTurnos";

interface Props {
  id: string;
  onClose: () => void;
  /** Absent for who may not decide differences. */
  onDecidir: ((decisao: Decisao) => void) | undefined;
}

/** One shift: opening and closing, the count, the movements and the decisions already taken. */
export function DetalheDoTurnoSheet({ id, onClose, onDecidir }: Props) {
  const detalhe = useDetalheDoTurno(id);
  const turno = detalhe.data?.turno;
  const pendente = turno?.fechadoEm != null && turno.situacao === "pendente";
  const cego = turno?.fechadoEm === null && turno.esperadoOculto;
  return (
    <BottomSheet
      open
      onOpenChange={(aberto) => {
        if (!aberto) {
          onClose();
        }
      }}
      size="lg"
      title={turno ? `Turno de ${diaEHora(turno.abertoEm)}` : "Turno"}
      description={turno ? `${situacaoDoTurno(turno).texto}.` : undefined}
      loading={detalhe.isPending}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Fechar
          </Button>
          {pendente && onDecidir ? (
            <>
              <Button variant="secondary" onClick={() => onDecidir({ id, modo: "recontar" })}>
                Recontar
              </Button>
              <Button onClick={() => onDecidir({ id, modo: "aprovar" })}>Aprovar diferença</Button>
            </>
          ) : null}
        </>
      }
    >
      {detalhe.isPending ? (
        <Skeleton rows={4} label="Carregando o turno" />
      ) : detalhe.isError || !turno ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void detalhe.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar este turno.
        </Notice>
      ) : (
        <div className="caixa-detalhe">
          {cego ? (
            <Notice tone="info">Conferência cega: os valores em dinheiro ficam ocultos até contar e fechar.</Notice>
          ) : null}
          <KeyValue
            items={[
              { label: "Abertura", value: `${hora(turno.abertoEm)} · fundo ${formatBRL(turno.fundoCentavos)}` },
              { label: "Fechamento", value: turno.fechadoEm ? diaEHora(turno.fechadoEm) : "em andamento" },
              { label: "Recebido em dinheiro", value: cego ? "Oculto" : formatBRL(turno.recebidoDinheiroCentavos) },
              ...(turno.fechadoEm && turno.diferencaCentavos !== null
                ? [
                    {
                      label: "Diferença em dinheiro",
                      value: <Diferenca centavos={turno.diferencaCentavos} texto={turno.diferencaTexto} />,
                    },
                  ]
                : []),
            ]}
          />
          {turno.fechadoEm ? (
            <SectionCard title="Conferência">
              <Conferencia turno={turno} contagens={detalhe.data.contagens} />
            </SectionCard>
          ) : null}
          <div className="caixa-tabela">
            <SectionCard title="Movimentos">
              {detalhe.data.movimentos.length === 0 ? (
                <p className="caixa-vazio">Nenhum suprimento ou sangria neste turno.</p>
              ) : (
                <ListaDeMovimentos movimentos={detalhe.data.movimentos} />
              )}
            </SectionCard>
          </div>
          {detalhe.data.aprovacoes.length > 0 ? (
            <SectionCard title="Decisões">
              <LogList label="Decisões">
                {detalhe.data.aprovacoes.map((a) => (
                  <LogItem
                    key={a.id}
                    title={a.tipo === "recontagem" ? "Recontagem" : "Aprovação"}
                    detail={`${diaEHora(a.criadoEm)} · ${a.motivo}`}
                    // The numbers of a decision are the total of the differences (cash and methods).
                    end={
                      <span className="caixa-mudo f4-num">
                        {a.tipo === "recontagem" ? `de ${formatBRL(a.diferencaAntesCentavos)} para ` : ""}
                        {formatBRL(a.diferencaDepoisCentavos)}
                      </span>
                    }
                  />
                ))}
              </LogList>
            </SectionCard>
          ) : null}
        </div>
      )}
    </BottomSheet>
  );
}
