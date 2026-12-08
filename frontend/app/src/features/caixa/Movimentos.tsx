import {
  Button,
  DataTable,
  formatBRL,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  Skeleton,
  ToneBadge,
  useFaixa,
} from "@flow4tech/design-system";
import type { UseQueryResult } from "@tanstack/react-query";
import "./caixa.css";
import { hora, type Movimento } from "./logica";

interface Props {
  consulta: UseQueryResult<Movimento[]>;
  /** Absent for who may not see payments: the button is not drawn. */
  onEstornar: (() => void) | undefined;
}

const descricao = (m: Movimento) => `${m.motivo}${m.destino ? ` · ${m.destino}` : ""}`;

function Tipo({ tipo }: { tipo: Movimento["tipo"] }) {
  return (
    <ToneBadge tone={tipo === "sangria" ? "warning" : "neutral"}>
      {tipo === "sangria" ? "Sangria" : "Suprimento"}
    </ToneBadge>
  );
}

function Valor({ movimento }: { movimento: Movimento }) {
  const entrada = movimento.tipo === "suprimento";
  return (
    <span className={entrada ? "caixa-entrada f4-num" : "f4-num"}>
      {entrada ? "+" : "−"}
      {formatBRL(movimento.valorCentavos)}
    </span>
  );
}

/** Supplies and withdrawals as the server sends them: a table from the tablet up, lines on the phone. */
export function ListaDeMovimentos({ movimentos }: { movimentos: Movimento[] }) {
  const celular = useFaixa() === "celular";
  return celular ? (
    <LogList>
      {movimentos.map((m) => (
        <LogItem
          key={m.id}
          title={<Tipo tipo={m.tipo} />}
          detail={descricao(m)}
          end={
            <span className="caixa-fim">
              <Valor movimento={m} />
              <span className="caixa-mudo f4-num">{hora(m.criadoEm)}</span>
            </span>
          }
        />
      ))}
    </LogList>
  ) : (
    <DataTable
      caption="Suprimentos e sangrias"
      columns={[
        { key: "hora", header: "Hora", cell: (m) => <span className="caixa-mudo f4-num">{hora(m.criadoEm)}</span> },
        { key: "tipo", header: "Tipo", cell: (m) => <Tipo tipo={m.tipo} /> },
        { key: "descricao", header: "Descrição", className: "caixa-descricao", cell: descricao },
        { key: "valor", header: "Valor", align: "end", cell: (m) => <Valor movimento={m} /> },
      ]}
      rows={movimentos}
      rowKey={(m) => m.id}
    />
  );
}

/** The movements card of the open shift: when, what, why and where to, how much, newest last. */
export function Movimentos({ consulta, onEstornar }: Props) {
  return (
    <div className="caixa-tabela">
      <SectionCard
        title="Movimentos do turno"
        actions={
          onEstornar ? (
            <Button variant="ghost" size="sm" onClick={onEstornar}>
              Estornar pagamento
            </Button>
          ) : undefined
        }
      >
        {consulta.isPending ? (
          <Skeleton rows={2} label="Carregando os movimentos" />
        ) : consulta.isError ? (
          <Notice
            tone="error"
            action={
              <Button variant="secondary" onClick={() => void consulta.refetch()}>
                Tentar novamente
              </Button>
            }
          >
            Não foi possível carregar os movimentos.
          </Notice>
        ) : consulta.data.length === 0 ? (
          <p className="caixa-vazio">Nenhum suprimento ou sangria neste turno.</p>
        ) : (
          <ListaDeMovimentos movimentos={consulta.data} />
        )}
      </SectionCard>
    </div>
  );
}
