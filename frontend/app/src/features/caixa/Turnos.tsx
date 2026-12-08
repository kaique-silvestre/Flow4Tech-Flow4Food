import {
  Button,
  Chip,
  DataTable,
  EmptyState,
  formatBRL,
  LogList,
  Notice,
  Pagination,
  Skeleton,
  StatCard,
  StatGrid,
  ToneBadge,
  useFaixa,
} from "@flow4tech/design-system";
import { useState } from "react";
import { Diferenca } from "./Conferencia";
import "./caixa.css";
import { useTurnos } from "./historico";
import { diaEHora, hora, type Turno } from "./logica";
import { FILTROS, type FiltroDeTurnos, filtrarTurnos, resumoDosTurnos, situacaoDoTurno } from "./regrasDosTurnos";

/** The server sends at most this many shifts, newest first. */
const LIMITE_DA_LISTA = 100;

const horario = (t: Turno) => `${hora(t.abertoEm)} a ${t.fechadoEm ? hora(t.fechadoEm) : "em andamento"}`;

function Situacao({ turno }: { turno: Turno }) {
  const { tom, texto } = situacaoDoTurno(turno);
  return <ToneBadge tone={tom}>{texto}</ToneBadge>;
}

const diferenca = (t: Turno) =>
  t.fechadoEm && t.diferencaCentavos !== null ? (
    <Diferenca centavos={t.diferencaCentavos} texto={t.diferencaTexto} />
  ) : (
    <span className="caixa-mudo">–</span>
  );

/** The shifts of the unit (only the caller's own without caixa:ver-todos): numbers, filters and the list; a shift opens its detail. */
export function Turnos({ onVer }: { onVer: (id: string) => void }) {
  const celular = useFaixa() === "celular";
  const consulta = useTurnos();
  const [filtro, setFiltro] = useState<FiltroDeTurnos>("todos");
  const [pagina, setPagina] = useState(1);
  const [porPagina, setPorPagina] = useState(10);

  if (consulta.isPending) {
    return <Skeleton rows={4} label="Carregando os turnos" />;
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
        Não foi possível carregar os turnos.
      </Notice>
    );
  }

  const turnos = consulta.data;
  if (turnos.length === 0) {
    return (
      <div className="caixa-fechado">
        <EmptyState plain title="Nenhum turno ainda">
          Os turnos aparecem aqui depois que um caixa é aberto.
        </EmptyState>
      </div>
    );
  }

  const resumo = resumoDosTurnos(turnos);
  const filtrados = filtrarTurnos(turnos, filtro);
  const atual = Math.min(pagina, Math.max(1, Math.ceil(filtrados.length / porPagina)));
  const linhas = filtrados.slice((atual - 1) * porPagina, atual * porPagina);
  const escolher = (id: FiltroDeTurnos) => {
    setFiltro(id);
    setPagina(1);
  };
  const paginacao = (
    <Pagination
      label="Páginas dos turnos"
      page={atual}
      pageSize={porPagina}
      total={filtrados.length}
      onPageChange={setPagina}
      pageSizes={[10, 25, 50]}
      onPageSizeChange={(n) => {
        setPorPagina(n);
        setPagina(1);
      }}
    />
  );
  return (
    <>
      <StatGrid label="Resumo dos turnos">
        <StatCard
          label="Turnos"
          value={resumo.total}
          note={turnos.length >= LIMITE_DA_LISTA ? "os mais recentes" : "nesta unidade"}
        />
        <StatCard
          label="Em andamento"
          value={resumo.abertos}
          note={resumo.abertos === 1 ? "caixa aberto agora" : "caixas abertos agora"}
        />
        <StatCard
          label="Com diferença"
          value={resumo.comDiferenca}
          note={`no dinheiro, de ${resumo.fechados} ${resumo.fechados === 1 ? "turno fechado" : "turnos fechados"}`}
        />
        <StatCard
          label="Saldo das diferenças"
          value={`${resumo.saldoCentavos < 0 ? "−" : ""}${formatBRL(Math.abs(resumo.saldoCentavos))}`}
          tone={resumo.saldoCentavos < 0 ? "alert" : undefined}
          note={
            resumo.saldoCentavos < 0
              ? "a menos no dinheiro"
              : resumo.saldoCentavos > 0
                ? "a mais no dinheiro"
                : "o dinheiro fecha em zero"
          }
        />
      </StatGrid>
      <div className="caixa-filtros" role="group" aria-label="Situação">
        {FILTROS.map((f) => (
          <Chip
            key={f.id}
            selected={filtro === f.id}
            count={filtrarTurnos(turnos, f.id).length}
            onClick={() => escolher(f.id)}
          >
            {f.nome}
          </Chip>
        ))}
      </div>
      {filtrados.length === 0 ? (
        <div className="caixa-fechado">
          <EmptyState
            plain
            title="Nenhum turno neste filtro"
            action={
              <Button variant="secondary" onClick={() => escolher("todos")}>
                Ver todos
              </Button>
            }
          >
            Escolha outra situação.
          </EmptyState>
        </div>
      ) : celular ? (
        <div className="caixa-turnos">
          <LogList label="Turnos">
            {linhas.map((t) => (
              <li key={t.id}>
                <button type="button" className="caixa-linha" onClick={() => onVer(t.id)}>
                  <span className="caixa-linha-texto">
                    <b>{diaEHora(t.abertoEm)}</b>
                    <small>{horario(t)}</small>
                  </span>
                  <span className="caixa-fim">
                    <Situacao turno={t} />
                    {t.fechadoEm ? diferenca(t) : null}
                  </span>
                </button>
              </li>
            ))}
          </LogList>
          {paginacao}
        </div>
      ) : (
        <DataTable
          caption="Turnos"
          columns={[
            { key: "turno", header: "Turno", cell: (t) => <b className="f4-num">{diaEHora(t.abertoEm)}</b> },
            { key: "horario", header: "Horário", cell: (t) => <span className="caixa-mudo f4-num">{horario(t)}</span> },
            { key: "diferenca", header: "Diferença em dinheiro", cell: diferenca },
            { key: "situacao", header: "Situação", cell: (t) => <Situacao turno={t} /> },
            {
              key: "ir",
              header: <span className="f4-visually-hidden">Abrir</span>,
              align: "end",
              cell: () => <span aria-hidden="true">›</span>,
            },
          ]}
          rows={linhas}
          rowKey={(t) => t.id}
          onRowClick={(t) => onVer(t.id)}
          footer={paginacao}
        />
      )}
    </>
  );
}
