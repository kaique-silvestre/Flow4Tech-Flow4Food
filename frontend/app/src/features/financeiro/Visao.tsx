import type { components } from "@flow4tech/api-client";
import {
  Button,
  type Column,
  DataTable,
  EmptyState,
  formatBRL,
  Icon,
  Notice,
  Select,
  Skeleton,
  StatCard,
  StatGrid,
  TextField,
  ToneBadge,
  Toolbar,
} from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { type ReactNode, useState } from "react";
import { api } from "../sessao/sessao";
import { dia, hojeIso } from "./logica";

type Fluxo = components["schemas"]["FluxoDeCaixaDto"];
type Periodo = components["schemas"]["PeriodoDoFluxoDto"];
type Item = components["schemas"]["ItemDoFluxoDto"];
type Conta = components["schemas"]["ContaFinanceiraDto"];

export type DestinoDoItem = "contas" | "receber";

/** Where a row of the flow leads: the bill to pay, or the receivables; any other origin is only text. */
export function destinoDoItem(item: Pick<Item, "origem" | "origemId">): DestinoDoItem | undefined {
  if (!item.origemId) {
    return undefined;
  }

  if (item.origem === "conta-pagar") {
    return "contas";
  }

  return item.origem === "repasse" || item.origem === "avulsa" || item.origem === "fiado" ? "receber" : undefined;
}

const ROTULO_DA_ORIGEM: Record<string, string> = {
  "conta-pagar": "Conta a pagar",
  repasse: "Repasse",
  avulsa: "A receber avulsa",
  fiado: "Fiado",
};

function somaDias(iso: string, n: number): string {
  const d = new Date(`${iso}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + n);
  return d.toISOString().slice(0, 10);
}

const brl = (v: number | string) => formatBRL(Number(v));

function Esqueleto() {
  return (
    <div className="fin-esqueleto">
      <Skeleton variant="card" rows={3} label="Carregando o fluxo de caixa" />
      <Skeleton rows={6} label="Carregando os períodos" />
    </div>
  );
}

function Periodos({ periodos, celular }: { periodos: readonly Periodo[]; celular: boolean }) {
  const faixa = (p: Periodo) => `${dia(p.inicio)} a ${dia(p.fim)}`;
  const negativo = (p: Periodo) =>
    p.diaNegativo ? (
      <ToneBadge tone="alert">
        <Icon name="warn" /> Saldo negativo
      </ToneBadge>
    ) : null;
  if (celular) {
    return (
      <ul className="cdp-lista" aria-label="Períodos do fluxo">
        {periodos.map((p) => (
          <li key={p.inicio} className="cdp-linha" data-parado={undefined}>
            <div className="cdp-topo">
              <span>{faixa(p)}</span>
              <span className="f4-num">{brl(p.saldoFinalCentavos)}</span>
            </div>
            <div>
              {negativo(p)}
              <small className="cdp-nota f4-num">
                Realizado +{brl(p.realizadoEntradasCentavos)} / -{brl(p.realizadoSaidasCentavos)}
              </small>
              <small className="cdp-nota f4-num">
                Projetado +{brl(p.projetadoEntradasCentavos)} / -{brl(p.projetadoSaidasCentavos)}
              </small>
            </div>
          </li>
        ))}
      </ul>
    );
  }

  const num = (f: (p: Periodo) => number | string): Column<Periodo>["cell"] => {
    return (p) => <span className="f4-num">{brl(f(p))}</span>;
  };
  const colunas: Column<Periodo>[] = [
    { key: "periodo", header: "Período", cell: (p) => <span className="f4-num">{faixa(p)}</span> },
    { key: "inicial", header: "Saldo inicial", align: "end", cell: num((p) => p.saldoInicialCentavos) },
    { key: "re", header: "Entradas realizadas", align: "end", cell: num((p) => p.realizadoEntradasCentavos) },
    { key: "rs", header: "Saídas realizadas", align: "end", cell: num((p) => p.realizadoSaidasCentavos) },
    { key: "pe", header: "Entradas projetadas", align: "end", cell: num((p) => p.projetadoEntradasCentavos) },
    { key: "ps", header: "Saídas projetadas", align: "end", cell: num((p) => p.projetadoSaidasCentavos) },
    { key: "final", header: "Saldo final", align: "end", cell: num((p) => p.saldoFinalCentavos) },
    { key: "alerta", header: "Situação", cell: (p) => negativo(p) ?? <span className="cdp-nota">Positivo</span> },
  ];
  return <DataTable caption="Períodos do fluxo de caixa" columns={colunas} rows={periodos} rowKey={(p) => p.inicio} />;
}

function Linhas({ itens, onIr }: { itens: readonly Item[]; onIr: (aba: DestinoDoItem) => void }) {
  const colunas: Column<Item>[] = [
    { key: "data", header: "Data", cell: (i) => <span className="f4-num">{dia(i.data)}</span> },
    {
      key: "descricao",
      header: "Descrição",
      cell: (i) => {
        const destino = destinoDoItem(i);
        const rotulo = ROTULO_DA_ORIGEM[i.origem] ?? i.origem;
        return (
          <>
            <strong>{i.descricao}</strong>
            <small className="cdp-nota">
              {destino ? (
                <Button
                  variant="ghost"
                  size="sm"
                  aria-label={`Ver ${rotulo}: ${i.descricao}`}
                  onClick={() => onIr(destino)}
                >
                  {rotulo}
                </Button>
              ) : (
                rotulo
              )}
            </small>
          </>
        );
      },
    },
    {
      key: "tipo",
      header: "Tipo",
      cell: (i) => (
        <ToneBadge tone={i.projetado ? "neutral" : "success"}>{i.projetado ? "Projetado" : "Realizado"}</ToneBadge>
      ),
    },
    {
      key: "valor",
      header: "Valor",
      align: "end",
      cell: (i) => (
        <span className="f4-num">
          {Number(i.valorCentavos) < 0 ? "Saída " : "Entrada "}
          {brl(i.valorCentavos)}
        </span>
      ),
    },
  ];
  return (
    <DataTable
      caption="Lançamentos do fluxo"
      columns={colunas}
      rows={itens}
      rowKey={(i) => `${i.origem}-${i.origemId ?? ""}-${i.data}-${i.valorCentavos}-${i.descricao}`}
    />
  );
}

/** Cash flow, realized and projected, of the unit (prototype #m=web&screen=financeiro&ntab=visao). */
export function Visao({ celular, onIr }: { celular: boolean; onIr: (aba: DestinoDoItem) => void }) {
  const hoje = hojeIso();
  const [filtro, setFiltro] = useState({
    de: somaDias(hoje, -30),
    ate: somaDias(hoje, 30),
    agrupar: "semana",
    conta: "",
  });
  const contas = useQuery({
    queryKey: ["financeiro", "contas-financeiras", "visao"],
    queryFn: async () => {
      const { data } = await api.GET("/financeiro/contas-financeiras");
      return (data ?? []) as Conta[];
    },
  });
  const consulta = useQuery({
    queryKey: ["financeiro", "fluxo", filtro],
    queryFn: async () => {
      const { data, response } = await api.GET("/financeiro/fluxo-de-caixa", {
        params: {
          query: {
            de: filtro.de,
            ate: filtro.ate,
            agrupar: filtro.agrupar,
            ...(filtro.conta ? { contaFinanceiraId: filtro.conta } : {}),
          },
        },
      });
      if (!data) {
        throw new Error(String(response.status));
      }

      return data as Fluxo;
    },
  });

  const controles = (
    <Toolbar>
      <TextField
        label="De"
        type="date"
        lang="pt-BR"
        value={filtro.de}
        max={filtro.ate || undefined}
        onChange={(e) => setFiltro({ ...filtro, de: e.target.value })}
      />
      <TextField
        label="Até"
        type="date"
        lang="pt-BR"
        value={filtro.ate}
        min={filtro.de || undefined}
        onChange={(e) => setFiltro({ ...filtro, ate: e.target.value })}
      />
      <Select
        label="Agrupar por"
        value={filtro.agrupar}
        onChange={(e) => setFiltro({ ...filtro, agrupar: e.target.value })}
      >
        <option value="semana">Semana</option>
        <option value="mes">Mês</option>
      </Select>
      <Select label="Conta" value={filtro.conta} onChange={(e) => setFiltro({ ...filtro, conta: e.target.value })}>
        <option value="">Todas as contas</option>
        {(contas.data ?? []).map((c) => (
          <option key={c.id} value={c.id}>
            {c.nome}
          </option>
        ))}
      </Select>
    </Toolbar>
  );

  let corpo: ReactNode;
  if (consulta.isPending) {
    corpo = <Esqueleto />;
  } else if (!consulta.data) {
    corpo =
      consulta.error?.message === "403" ? (
        <Notice tone="info">Você não tem permissão para ver o fluxo de caixa.</Notice>
      ) : (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar o fluxo de caixa.
        </Notice>
      );
  } else {
    const f = consulta.data;
    const negativos = f.diasNegativos;
    corpo = (
      <>
        <StatGrid label="Resumo do fluxo">
          <StatCard label="Saldo inicial" value={brl(f.saldoInicialCentavos)} note={`Em ${dia(f.de)}`} />
          <StatCard
            label="Saldo final"
            value={brl(f.saldoFinalCentavos)}
            tone={Number(f.saldoFinalCentavos) < 0 ? "alert" : undefined}
            note={`Em ${dia(f.ate)}`}
          />
          <StatCard
            label="Dias negativos"
            value={String(negativos.length)}
            tone={negativos.length > 0 ? "alert" : undefined}
            note={negativos.length > 0 ? `Primeiro em ${dia(negativos[0]?.data ?? f.de)}` : "Saldo nunca fica negativo"}
          />
        </StatGrid>
        {negativos.length > 0 ? (
          <Notice tone="warning" icon="warn" title="Atenção: saldo negativo">
            O saldo fica negativo em: {negativos.map((d) => `${dia(d.data)} (${brl(d.saldoCentavos)})`).join(", ")}.
          </Notice>
        ) : null}
        {f.comProjecao ? null : (
          <Notice tone="info">Com uma conta escolhida só aparece o que já foi realizado, sem projeção.</Notice>
        )}
        {f.periodos.length === 0 && f.itens.length === 0 ? (
          <EmptyState title="Nenhum movimento no período">Mude o período ou a conta.</EmptyState>
        ) : (
          <>
            <Periodos periodos={f.periodos} celular={celular} />
            <Linhas itens={f.itens} onIr={onIr} />
          </>
        )}
        {f.itensCortados ? (
          <Notice tone="info">
            Mostrando só os primeiros lançamentos. Os totais estão completos; reduza o período para ver todos.
          </Notice>
        ) : null}
      </>
    );
  }

  return (
    <>
      {controles}
      {corpo}
    </>
  );
}
