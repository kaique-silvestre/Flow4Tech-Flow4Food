import {
  Button,
  type Column,
  DataTable,
  EmptyState,
  formatBRL,
  Notice,
  SearchField,
  Skeleton,
  StatCard,
  StatGrid,
  ToneBadge,
  Toolbar,
  useFaixa,
} from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import type { Permissoes } from "../sessao/permissoes";
import { Seta } from "./comum";
import { Recusado } from "./consultas";
import { type Devedor, useContasDeFiado } from "./consultasDoCredito";
import { filtrarPorNome, situacaoDoFiado, totaisDoFiado } from "./credito";
import { FalhaDoCredito } from "./DialogoDeCredito";
import { ReceberDialogo } from "./DialogosDoFiado";

const fichaNoFiado = (cliente: string) => ({ ltab: "fiado" as const, cliente, ktab: "fiado" as const });

function Selo({ conta }: { conta: Devedor }) {
  const { tom, texto } = situacaoDoFiado(conta);
  return <ToneBadge tone={tom}>{texto}</ToneBadge>;
}

function Resumo({ contas }: { contas: Devedor[] }) {
  const t = totaisDoFiado(contas);
  const clientes = (n: number) => `${n} ${n === 1 ? "cliente" : "clientes"}`;
  return (
    <StatGrid label="Resumo do fiado">
      <StatCard label="Em aberto" value={formatBRL(t.abertoCentavos)} note={`${clientes(t.devedores)} devendo`} />
      <StatCard
        label="Limite concedido"
        value={formatBRL(t.limiteCentavos)}
        note={`${clientes(t.comLimite)} com limite`}
      />
    </StatGrid>
  );
}

/** On the tablet the limit goes under the name: with its own column the names broke into pieces. Who owes can be received from the row. */
function colunas(estreita: boolean, onReceber: ((id: string) => void) | null): Column<Devedor>[] {
  const limite: Column<Devedor> = {
    key: "limite",
    header: "Limite",
    align: "end",
    cell: (c) => formatBRL(c.limiteCentavos),
  };
  return [
    {
      key: "cliente",
      header: "Cliente",
      cell: (c) => (
        <>
          <Link to="/gestao/clientes" search={fichaNoFiado(c.clienteId)} className="cli-nome" tabIndex={-1}>
            {c.nome}
          </Link>
          {estreita ? <small className="cli-sub f4-num">Limite {formatBRL(c.limiteCentavos)}</small> : null}
        </>
      ),
    },
    ...(estreita ? [] : [limite]),
    { key: "aberto", header: "Em aberto", align: "end", cell: (c) => formatBRL(c.dividaCentavos) },
    { key: "disponivel", header: "Disponível", align: "end", cell: (c) => formatBRL(c.disponivelCentavos) },
    { key: "situacao", header: "Situação", cell: (c) => <Selo conta={c} /> },
    {
      key: "acao",
      header: <span className="f4-visually-hidden">Ações</span>,
      align: "end",
      cell: (c) =>
        onReceber && c.dividaCentavos > 0 ? (
          <Button
            variant="secondary"
            size="sm"
            aria-label={`Receber de ${c.nome}`}
            onClick={() => onReceber(c.clienteId)}
          >
            Receber
          </Button>
        ) : (
          <Seta />
        ),
    },
  ];
}

/** On the phone the card opens the record, where the receipt is: a button inside a link is not one. */
function Cartoes({ contas }: { contas: Devedor[] }) {
  return (
    <ul className="cli-cartoes" aria-label="Fiado">
      {contas.map((c) => (
        <li key={c.clienteId}>
          <Link to="/gestao/clientes" search={fichaNoFiado(c.clienteId)} className="f4-section cli-cartao">
            <span className="cli-texto">
              <b>{c.nome}</b>
              <b className="cli-valor f4-num">
                <span className="f4-visually-hidden">Em aberto </span>
                {formatBRL(c.dividaCentavos)}
              </b>
              <span className="cli-sub f4-num">
                Limite {formatBRL(c.limiteCentavos)} · disponível {formatBRL(c.disponivelCentavos)}
              </span>
              <Selo conta={c} />
            </span>
          </Link>
        </li>
      ))}
    </ul>
  );
}

/**
 * The "Fiado" tab of the customers (prototype `ltab=fiado`): who has a limit or owes, the largest debt first as the server orders it. The server has no due date, so the prototype's overdue columns are
 * not here.
 */
export function FiadoTab({ permissoes, onAbrir }: { permissoes: Permissoes; onAbrir: (id: string) => void }) {
  const faixa = useFaixa();
  const consulta = useContasDeFiado();
  const [busca, setBusca] = useState("");
  const [recebendo, setRecebendo] = useState<string | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const recusado = consulta.error instanceof Recusado;
  const contas = recusado ? undefined : consulta.data;
  const visiveis = contas ? filtrarPorNome(contas, busca) : [];
  const devedor = contas?.find((c) => c.clienteId === recebendo);
  const recebe = permissoes.pode("fiado:receber") && permissoes.pode("pagamento:ver");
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
      {consulta.isPending ? <Skeleton rows={5} label="Carregando o fiado" /> : null}
      {contas?.length === 0 ? (
        <EmptyState title="Nenhum cliente com fiado">
          {permissoes.pode("fiado:definir-limite")
            ? "Abra um cadastro na aba Clientes e libere o fiado com um limite."
            : null}
        </EmptyState>
      ) : null}
      {contas && contas.length > 0 ? (
        <>
          <Resumo contas={contas} />
          <Toolbar>
            <SearchField
              label="Buscar cliente com fiado"
              placeholder="Buscar cliente com fiado"
              value={busca}
              onChange={(e) => setBusca(e.target.value)}
            />
          </Toolbar>
          {visiveis.length === 0 ? (
            <EmptyState
              title="Nenhum cliente encontrado"
              action={
                <Button variant="secondary" onClick={() => setBusca("")}>
                  Limpar busca
                </Button>
              }
            >
              Nada com “{busca.trim()}” no fiado.
            </EmptyState>
          ) : faixa === "celular" ? (
            <Cartoes contas={visiveis} />
          ) : (
            <DataTable
              caption="Fiado"
              columns={colunas(
                faixa === "tablet",
                recebe
                  ? (id) => {
                      setAviso(null);
                      setRecebendo(id);
                    }
                  : null,
              )}
              rows={visiveis}
              rowKey={(c) => c.clienteId}
              onRowClick={(c) => onAbrir(c.clienteId)}
              tall
            />
          )}
        </>
      ) : null}
      {devedor ? (
        <ReceberDialogo
          clienteId={devedor.clienteId}
          nome={devedor.nome}
          dividaCentavos={devedor.dividaCentavos}
          onFechar={() => setRecebendo(null)}
          onRecebido={(texto) => {
            setAviso(texto);
            setRecebendo(null);
          }}
        />
      ) : null}
    </div>
  );
}
