import { Button, formatBRL, Notice, SearchField, Skeleton, ToneBadge, useFaixa } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import type { Permissoes } from "../sessao/permissoes";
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
    <dl className="caixa-card caixa-valores" aria-label="Resumo do fiado">
      <div>
        <dt>Em aberto · {clientes(t.devedores)} devendo</dt>
        <dd className="f4-num">{formatBRL(t.abertoCentavos)}</dd>
      </div>
      <div>
        <dt>Limite concedido · {clientes(t.comLimite)} com limite</dt>
        <dd className="f4-num">{formatBRL(t.limiteCentavos)}</dd>
      </div>
    </dl>
  );
}

/**
 * The whole row opens the record with the mouse; the name is the link the keyboard reaches. Who owes can be received from the row. On the tablet the limit goes under the name: with its own column the
 * names broke into pieces.
 */
function Tabela({
  contas,
  estreita,
  onAbrir,
  onReceber,
}: {
  contas: Devedor[];
  estreita: boolean;
  onAbrir: (id: string) => void;
  onReceber: ((id: string) => void) | null;
}) {
  return (
    <div className="central-rolagem">
      <table className="central-tabela clientes-tabela clientes-fiado" aria-label="Fiado">
        <thead>
          <tr>
            <th scope="col">Cliente</th>
            {estreita ? null : (
              <th scope="col" className="central-num">
                Limite
              </th>
            )}
            <th scope="col" className="central-num">
              Em aberto
            </th>
            <th scope="col" className="central-num">
              Disponível
            </th>
            <th scope="col">Situação</th>
          </tr>
        </thead>
        <tbody>
          {contas.map((c) => (
            <tr
              key={c.clienteId}
              onClick={(e) => {
                if (!(e.target as Element).closest("a, button")) {
                  onAbrir(c.clienteId);
                }
              }}
            >
              <td>
                <Link to="/gestao/clientes" search={fichaNoFiado(c.clienteId)}>
                  {c.nome}
                </Link>
                {estreita ? <span className="clientes-email f4-num">Limite {formatBRL(c.limiteCentavos)}</span> : null}
              </td>
              {estreita ? null : <td className="central-num f4-num">{formatBRL(c.limiteCentavos)}</td>}
              <td className="central-num f4-num">{formatBRL(c.dividaCentavos)}</td>
              <td className="central-num f4-num">{formatBRL(c.disponivelCentavos)}</td>
              <td>
                <div className="clientes-situacao">
                  <Selo conta={c} />
                  {onReceber && c.dividaCentavos > 0 ? (
                    <Button
                      variant="secondary"
                      aria-label={`Receber de ${c.nome}`}
                      onClick={() => onReceber(c.clienteId)}
                    >
                      Receber
                    </Button>
                  ) : (
                    <span className="clientes-abrir" aria-hidden="true">
                      ›
                    </span>
                  )}
                </div>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** On the phone the card opens the record, where the receipt is: a button inside a link is not one. */
function Cartoes({ contas }: { contas: Devedor[] }) {
  return (
    <ul className="comanda-list clientes-cartoes" aria-label="Fiado">
      {contas.map((c) => (
        <li key={c.clienteId}>
          <Link to="/gestao/clientes" search={fichaNoFiado(c.clienteId)} className="comanda-card">
            <span className="comanda-card-nome">{c.nome}</span>
            <span className="comanda-card-valor f4-num">
              <span className="f4-visually-hidden">Em aberto </span>
              {formatBRL(c.dividaCentavos)}
            </span>
            <span className="comanda-card-meta f4-num">
              Limite {formatBRL(c.limiteCentavos)} · disponível {formatBRL(c.disponivelCentavos)}
            </span>
            <Selo conta={c} />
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
    <>
      <p className="caixa-lead">
        Quem tem limite de fiado ou deve aparece aqui. Quem deve continua na lista até pagar.
      </p>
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
        <div className="app-empty">
          <p>
            Nenhum cliente com fiado.
            {permissoes.pode("fiado:definir-limite")
              ? " Abra um cadastro na aba Clientes e libere o fiado com um limite."
              : ""}
          </p>
        </div>
      ) : null}
      {contas && contas.length > 0 ? (
        <>
          <Resumo contas={contas} />
          <SearchField
            label="Buscar cliente com fiado"
            placeholder="Buscar cliente com fiado"
            className="clientes-busca"
            value={busca}
            onChange={(e) => setBusca(e.target.value)}
          />
          {visiveis.length === 0 ? (
            <div className="app-empty comandas-nada">
              <p>Nada com “{busca.trim()}” no fiado.</p>
              <Button variant="secondary" onClick={() => setBusca("")}>
                Limpar busca
              </Button>
            </div>
          ) : faixa === "celular" ? (
            <Cartoes contas={visiveis} />
          ) : (
            <Tabela
              contas={visiveis}
              estreita={faixa === "tablet"}
              onAbrir={onAbrir}
              onReceber={
                recebe
                  ? (id) => {
                      setAviso(null);
                      setRecebendo(id);
                    }
                  : null
              }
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
    </>
  );
}
