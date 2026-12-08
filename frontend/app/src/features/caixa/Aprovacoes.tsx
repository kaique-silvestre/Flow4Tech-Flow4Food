import {
  Button,
  DataTable,
  EmptyState,
  formatBRL,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  Skeleton,
  useFaixa,
} from "@flow4tech/design-system";
import type { UseQueryResult } from "@tanstack/react-query";
import { Conferencia, Diferenca } from "./Conferencia";
import "./caixa.css";
import type { Decisao } from "./DecisaoSheet";
import { useDetalheDoTurno } from "./dados";
import { useTurnos } from "./historico";
import { diaEHora, diferencaTotal, hora, type Turno } from "./logica";

interface Props {
  consulta: UseQueryResult<Turno[]>;
  onVer: (id: string) => void;
  onDecidir: (decisao: Decisao) => void;
}

/** The closed shifts above the tolerance, one card each with its count and the two decisions, and the latest approved ones (caixa:ver-todos). */
export function Aprovacoes({ consulta, onVer, onDecidir }: Props) {
  if (consulta.isPending) {
    return <Skeleton rows={3} label="Carregando as diferenças pendentes" />;
  }

  if (consulta.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void consulta.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar as diferenças pendentes.
      </Notice>
    );
  }

  return (
    <>
      {consulta.data.length === 0 ? (
        <div className="caixa-fechado">
          <EmptyState plain title="Nada para aprovar">
            Nenhuma diferença acima da tolerância aguardando conferência.
          </EmptyState>
        </div>
      ) : (
        consulta.data.map((t) => <Pendencia key={t.id} turno={t} onVer={onVer} onDecidir={onDecidir} />)
      )}
      <Aprovadas onVer={onVer} />
    </>
  );
}

function Pendencia({ turno, onVer, onDecidir }: Omit<Props, "consulta"> & { turno: Turno }) {
  const detalhe = useDetalheDoTurno(turno.id);
  const contagens = detalhe.data?.contagens ?? [];
  const nome = `Turno de ${diaEHora(turno.abertoEm)}`;
  const dinheiro = turno.diferencaCentavos ?? 0;
  // With other methods counted, the cash alone may not be what is out: the card says the same sum the server measures.
  const total = diferencaTotal(
    dinheiro,
    contagens.map((c) => c.diferencaCentavos),
  );
  return (
    <div className="caixa-tabela">
      <SectionCard
        title={nome}
        description={turno.fechadoEm ? `Fechado às ${hora(turno.fechadoEm)}.` : undefined}
        actions={
          <span className="caixa-fim caixa-total">
            {contagens.length === 0 ? (
              <Diferenca centavos={dinheiro} texto={turno.diferencaTexto} />
            ) : (
              <b className="f4-num">{formatBRL(total)}</b>
            )}
            <span className="caixa-mudo">
              {contagens.length === 0 ? "aguarda aprovação" : "em diferenças, aguarda aprovação"}
            </span>
          </span>
        }
      >
        {detalhe.isPending ? (
          <Skeleton rows={2} label="Carregando o caixa" />
        ) : detalhe.isError ? (
          <Notice
            tone="error"
            action={
              <Button variant="secondary" onClick={() => void detalhe.refetch()}>
                Tentar novamente
              </Button>
            }
          >
            Não foi possível carregar este caixa.
          </Notice>
        ) : (
          <Conferencia turno={detalhe.data.turno} contagens={contagens} nome={`Conferência do ${nome}`} semSituacao />
        )}
        <div className="caixa-botoes">
          <Button size="sm" disabled={!detalhe.data} onClick={() => onDecidir({ id: turno.id, modo: "aprovar" })}>
            Aprovar diferença
          </Button>
          <Button
            size="sm"
            variant="secondary"
            disabled={!detalhe.data}
            onClick={() => onDecidir({ id: turno.id, modo: "recontar" })}
          >
            Recontar
          </Button>
          <Button size="sm" variant="ghost" onClick={() => onVer(turno.id)}>
            Ver turno
          </Button>
        </div>
      </SectionCard>
    </div>
  );
}

function Motivo({ id }: { id: string }) {
  const detalhe = useDetalheDoTurno(id);
  const aprovacao = detalhe.data?.aprovacoes.filter((a) => a.tipo === "aprovacao").at(-1);
  return <span className="caixa-mudo caixa-descricao">{aprovacao?.motivo ?? "…"}</span>;
}

/** The five most recently opened shifts whose difference was approved. A failure or none: the section is not drawn. */
function Aprovadas({ onVer }: { onVer: (id: string) => void }) {
  const celular = useFaixa() === "celular";
  const aprovadas = (useTurnos().data ?? []).filter((t) => t.situacao === "aprovada").slice(0, 5);
  if (aprovadas.length === 0) {
    return null;
  }

  const diferenca = (t: Turno) => <Diferenca centavos={t.diferencaCentavos ?? 0} texto={t.diferencaTexto} />;
  return (
    <div className="caixa-tabela">
      <SectionCard title="Aprovadas recentemente">
        {celular ? (
          <LogList>
            {aprovadas.map((t) => (
              <LogItem
                key={t.id}
                title={
                  <Button variant="ghost" size="sm" className="caixa-turno-link" onClick={() => onVer(t.id)}>
                    {diaEHora(t.abertoEm)}
                  </Button>
                }
                detail={<Motivo id={t.id} />}
                end={diferenca(t)}
              />
            ))}
          </LogList>
        ) : (
          <DataTable
            caption="Aprovadas recentemente"
            columns={[
              { key: "turno", header: "Turno", cell: (t) => <b className="f4-num">{diaEHora(t.abertoEm)}</b> },
              { key: "diferenca", header: "Diferença em dinheiro", cell: diferenca },
              { key: "motivo", header: "Motivo", cell: (t) => <Motivo id={t.id} /> },
            ]}
            rows={aprovadas}
            rowKey={(t) => t.id}
            onRowClick={(t) => onVer(t.id)}
          />
        )}
      </SectionCard>
    </div>
  );
}
