import { BottomSheet, Button, Icon, Notice, SearchField, Skeleton, useFaixa } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useContext, useEffect, useState } from "react";
import { Recusado, useCliente, useClientes, useComandasParaVinculo } from "../../clientes/consultas";
import { useContasDeFiado } from "../../clientes/consultasDoCredito";
import { formatarContato, mensagemDeErro, SEM_CONEXAO, SEM_PERMISSAO, situacaoDoCliente } from "../../clientes/logica";
import { api } from "../../sessao/sessao";
import { NomeDaComanda } from "../Folhas";
import type { Comanda } from "../tipos";
import { useCaixaNaTela } from "./useCaixaNaTela";

/** The link between the open comanda and one customer, sent with the version of the comanda (a change made elsewhere is a conflict, not an overwrite). */
interface Vinculo {
  comanda: Comanda;
  versao: { current: number };
  atualizarDados: () => Promise<void>;
  setAviso: (aviso: string | null) => void;
  pode: (permissao: string) => boolean;
}

/** Writes the link (`null` takes it off). Answers the sentence of a refusal, or null when it went through. */
function useGravarVinculo({ comanda, versao, atualizarDados }: Vinculo) {
  const queryClient = useQueryClient();
  return async (clienteId: string | null): Promise<string | null> => {
    try {
      const { data, error, response } = await api.PUT("/comandas/{comandaId}/cliente", {
        params: { path: { comandaId: comanda.id } },
        body: { versao: versao.current, clienteId },
      });
      if (data) {
        versao.current = Math.max(versao.current, Number(data.versao));
        await atualizarDados();
        return null;
      }

      if (typeof error?.versaoAtual === "number") {
        versao.current = Math.max(versao.current, error.versaoAtual);
      }

      // Refused: what is on the screen may be old now, the comanda or the customer.
      await Promise.all([atualizarDados(), queryClient.invalidateQueries({ queryKey: ["clientes"] })]);
      return mensagemDeErro(response.status, error?.codigo);
    } catch {
      return SEM_CONEXAO;
    }
  };
}

function Vinculado(props: Vinculo & { clienteId: string; podeTirar: boolean }) {
  const { comanda, clienteId, podeTirar, setAviso } = props;
  const cliente = useCliente(clienteId);
  const gravar = useGravarVinculo(props);
  const [enviando, setEnviando] = useState(false);
  const nome = cliente.data?.nome ?? "Cliente";

  async function tirar() {
    setAviso(null);
    setEnviando(true);
    const falha = await gravar(null);
    setEnviando(false);
    setAviso(falha ?? `Cliente desvinculado da comanda ${comanda.numeroTexto}.`);
  }

  return (
    <span className="co-cliente">
      <Icon name="menu-usuarios" size={13} />
      <span className="co-cliente-nome">{nome}</span>
      {podeTirar ? (
        <button type="button" aria-label={`Tirar ${nome} da comanda`} disabled={enviando} onClick={() => void tirar()}>
          ×
        </button>
      ) : null}
    </span>
  );
}

/** The customer in the header of the comanda (prototype `.cx-chip` and "+ Cliente"). Mounted only for who may see customers and comandas. */
export function Cliente({
  aberta,
  escolhendo,
  onEscolher,
  naConta,
  ...vinculo
}: Vinculo & {
  aberta: boolean;
  escolhendo: boolean;
  onEscolher: (escolhendo: boolean) => void;
  /** In the header of the bill: the chip only names (the answer of a removal would show behind the bill) and "+ Cliente" waits for a payment in flight. */
  naConta?: { ocupado: boolean };
}) {
  const comandas = useComandasParaVinculo();
  const desta = comandas.data?.find((c) => c.id === vinculo.comanda.id);
  const podeVincular = aberta && vinculo.pode("cliente:vincular");
  if (desta?.clienteId) {
    return <Vinculado {...vinculo} clienteId={desta.clienteId} podeTirar={podeVincular && !naConta} />;
  }

  return desta && podeVincular ? (
    <button
      type="button"
      className="co-chip"
      data-acao="cliente"
      aria-expanded={escolhendo}
      disabled={naConta?.ocupado}
      onClick={() => onEscolher(!escolhendo)}
    >
      <span>+ Cliente</span>
    </button>
  ) : null;
}

/** One request per pause in the typing, not one per letter. */
function useDepoisDaPausa(valor: string): string {
  const [atrasado, setAtrasado] = useState(valor);
  useEffect(() => {
    const espera = setTimeout(() => setAtrasado(valor), 300);
    return () => clearTimeout(espera);
  }, [valor]);
  return atrasado;
}

/** How many answers of the search are offered: typing more narrows them. */
const NA_TELA = 6;

/** The search and its answers. Only a customer with the consent in force is linked to something new. */
function Busca(props: Vinculo & { onFeito: () => void }) {
  const { comanda, pode, setAviso, onFeito } = props;
  const gravar = useGravarVinculo(props);
  const [busca, setBusca] = useState("");
  const procurado = useDepoisDaPausa(busca.trim());
  const consulta = useClientes(procurado, true);
  const fiado = useContasDeFiado(pode("fiado:ver"));
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string | null>(null);
  const comFiado = new Set(fiado.data?.map((c) => c.clienteId));
  const clientes = consulta.data?.filter((c) => situacaoDoCliente(c).vigente).slice(0, NA_TELA);

  async function escolher(clienteId: string) {
    setErro(null);
    setEnviando(true);
    const falha = await gravar(clienteId);
    setEnviando(false);
    if (falha) {
      setErro(falha);
      return;
    }

    setAviso(`Cliente vinculado à comanda ${comanda.numeroTexto}.`);
    onFeito();
  }

  return (
    <>
      <SearchField
        label="Buscar cliente"
        placeholder="Buscar por nome ou telefone…"
        value={busca}
        onChange={(e) => setBusca(e.target.value)}
      />
      {erro ? (
        <p role="alert" className="f4-field-error">
          {erro}
        </p>
      ) : null}
      {consulta.isPending && !consulta.isError ? <Skeleton rows={3} label="Carregando os clientes" /> : null}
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
          {procurado === "" ? "Nenhum cliente para vincular." : `Nenhum cliente com “${procurado}”.`}
        </p>
      ) : null}
      {clientes && clientes.length > 0 ? (
        <ul className="co-resultados" aria-label="Clientes encontrados">
          {clientes.map((c) => (
            <li key={c.id}>
              <button type="button" disabled={enviando} onClick={() => void escolher(c.id)}>
                <b>{c.nome}</b>
                <span>
                  {formatarContato("telefone", c.telefone) ?? "sem telefone"}
                  {comFiado.has(c.id) ? " · fiado" : ""}
                </span>
              </button>
            </li>
          ))}
        </ul>
      ) : null}
    </>
  );
}

/** On the computer the search opens on top of the bill (prototype `.cx-pk`). */
function BuscaNaConta(props: Vinculo & { onFechar: () => void }) {
  const caixa = useCaixaNaTela<HTMLElement>(props.onFechar, "input");
  return (
    <section ref={caixa} className="co-picker" aria-label="Vincular cliente">
      <div className="co-picker-topo">
        <b>Vincular cliente</b>
        <Button variant="secondary" size="sm" onClick={props.onFechar}>
          Fechar
        </Button>
      </div>
      <Busca {...props} onFeito={props.onFechar} />
    </section>
  );
}

/** Choosing the customer of the comanda: a box in the bill on the computer, a sheet on the phone and the tablet. Mounted only while choosing. */
export function VincularCliente(props: Vinculo & { onFechar: () => void }) {
  const computador = useFaixa() === "computador";
  const nome = useContext(NomeDaComanda);
  if (computador) {
    return <BuscaNaConta {...props} />;
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && props.onFechar()}
      title="Vincular cliente"
      trail={[nome, "Vincular cliente"]}
      footer={
        <Button variant="secondary" onClick={props.onFechar}>
          Fechar
        </Button>
      }
    >
      <Busca {...props} onFeito={props.onFechar} />
    </BottomSheet>
  );
}
