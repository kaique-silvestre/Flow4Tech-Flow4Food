import { Button, Notice, SearchField, Skeleton } from "@flow4tech/design-system";
import { useEffect, useState } from "react";
import { Recusado, useCliente, useClientes } from "../../clientes/consultas";
import { formatarContato, SEM_PERMISSAO } from "../../clientes/logica";
import "../comanda-acoes.css";
import "../recebimento.css";

/** How many answers of the search are offered: typing more narrows them. */
const NA_TELA = 5;

/** One request per pause in the typing, not one per letter. */
function useDepoisDaPausa(valor: string): string {
  const [atrasado, setAtrasado] = useState(valor);
  useEffect(() => {
    const espera = setTimeout(() => setAtrasado(valor), 300);
    return () => clearTimeout(espera);
  }, [valor]);
  return atrasado;
}

function Escolhido({
  clienteId,
  desabilitado,
  onTrocar,
}: {
  clienteId: string;
  desabilitado: boolean;
  onTrocar: () => void;
}) {
  const cliente = useCliente(clienteId);
  return (
    <p className="rc-fiado-escolhido">
      <span>
        Fiado de <b>{cliente.data?.nome ?? "cliente"}</b>
      </span>
      <Button variant="secondary" size="sm" disabled={desabilitado} onClick={onTrocar}>
        Trocar
      </Button>
    </p>
  );
}

/**
 * Who owes the fiado line of the bill (`conta-credito`): the customer is searched through the same route the comanda's customer uses, and chosen by tap. Only an active customer is offered; the
 * server still decides (unavailable customer, limit).
 */
export function ClienteDoFiado({
  clienteId,
  desabilitado,
  onEscolher,
}: {
  clienteId: string | null;
  desabilitado: boolean;
  onEscolher: (clienteId: string | null) => void;
}) {
  const [busca, setBusca] = useState("");
  const procurado = useDepoisDaPausa(busca.trim());
  const consulta = useClientes(procurado, clienteId === null);

  if (clienteId !== null) {
    return <Escolhido clienteId={clienteId} desabilitado={desabilitado} onTrocar={() => onEscolher(null)} />;
  }

  const clientes = consulta.data?.filter((c) => c.estado === "ativo").slice(0, NA_TELA);
  return (
    <section className="rc-fiado" aria-label="Cliente do fiado">
      <SearchField
        label="Cliente do fiado"
        placeholder="Buscar por nome ou telefone…"
        value={busca}
        onChange={(e) => setBusca(e.target.value)}
      />
      {consulta.isPending && !consulta.isError ? <Skeleton rows={2} label="Carregando os clientes" /> : null}
      {consulta.error instanceof Recusado ? (
        <Notice tone="info">{SEM_PERMISSAO}</Notice>
      ) : consulta.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" size="sm" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar os clientes.
        </Notice>
      ) : null}
      {clientes?.length === 0 ? (
        <p className="comanda-vazio">
          {procurado === "" ? "Nenhum cliente cadastrado." : `Nenhum cliente com “${procurado}”.`}
        </p>
      ) : null}
      {clientes && clientes.length > 0 ? (
        <ul className="co-resultados" aria-label="Clientes encontrados">
          {clientes.map((c) => (
            <li key={c.id}>
              <button type="button" disabled={desabilitado} onClick={() => onEscolher(c.id)}>
                <b>{c.nome}</b>
                <span>{formatarContato("telefone", c.telefone) ?? "sem telefone"}</span>
              </button>
            </li>
          ))}
        </ul>
      ) : null}
    </section>
  );
}
