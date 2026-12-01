import { Button, LogItem, LogList, Notice, SectionCard, Skeleton } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { nomeExibido } from "../comandas/tipos";
import { api } from "../sessao/sessao";
import { type Cliente, useComandasParaVinculo } from "./consultas";
import { mensagemDeErro, SEM_CONEXAO } from "./logica";

interface Aviso {
  tom: "info" | "error";
  texto: string;
}

/**
 * The optional link between this customer and an open comanda of the unit, sent with the version of the comanda (a change made elsewhere is a conflict, not an overwrite). A customer without a consent in
 * force is not linked to anything new: only the links that exist are listed, to be undone.
 */
export function ComandasDoCliente({ cliente, vigente }: { cliente: Cliente; vigente: boolean }) {
  const queryClient = useQueryClient();
  const consulta = useComandasParaVinculo();
  const [aviso, setAviso] = useState<Aviso | null>(null);
  const [enviando, setEnviando] = useState<string | null>(null);
  const comandas = consulta.data?.filter((c) => vigente || c.clienteId === cliente.id);

  async function vincular(comandaId: string, versao: number, clienteId: string | null, ok: string) {
    setEnviando(comandaId);
    setAviso(null);
    try {
      const { error, response } = await api.PUT("/comandas/{comandaId}/cliente", {
        params: { path: { comandaId } },
        body: { versao, clienteId },
      });
      setAviso(
        response.ok
          ? { tom: "info", texto: ok }
          : { tom: "error", texto: mensagemDeErro(response.status, error?.codigo) },
      );
      // Success or refusal, what is on the screen may be old now: the comandas, and the customer when the server says it cannot be linked.
      await queryClient.invalidateQueries({ queryKey: ["comandas"] });
      if (error?.codigo === "cliente-indisponivel" || error?.codigo === "cliente-nao-encontrado") {
        await queryClient.invalidateQueries({ queryKey: ["clientes"] });
      }
    } catch {
      setAviso({ tom: "error", texto: SEM_CONEXAO });
    } finally {
      setEnviando(null);
    }
  }

  return (
    <div className="cli-pilha">
      <SectionCard
        title="Comandas abertas"
        description={
          vigente
            ? "Ligar o cliente a uma comanda é opcional."
            : "Sem consentimento vigente, o cliente não entra em comanda nova."
        }
      >
        {consulta.isPending ? <Skeleton rows={2} label="Carregando as comandas" /> : null}
        {consulta.isError ? (
          <Notice
            tone="error"
            action={
              <Button variant="secondary" onClick={() => void consulta.refetch()}>
                Tentar novamente
              </Button>
            }
          >
            Não foi possível carregar as comandas.
          </Notice>
        ) : null}
        {comandas?.length === 0 ? (
          <p className="f4-field-hint">
            {vigente ? "Nenhuma comanda aberta para vincular." : "Nenhuma comanda aberta com este cliente."}
          </p>
        ) : null}
        {comandas && comandas.length > 0 ? (
          <LogList label="Comandas abertas">
            {comandas.map((c) => {
              const deste = c.clienteId === cliente.id;
              const acao = deste ? "Desvincular" : c.clienteId ? "Substituir cliente" : "Vincular";
              const nome = `${nomeExibido(c)} ${c.numeroTexto}`;
              return (
                <LogItem
                  key={c.id}
                  title={nome}
                  detail={deste ? "Deste cliente" : c.clienteId ? "Com outro cliente" : "Sem cliente"}
                  end={
                    <Button
                      variant="secondary"
                      size="sm"
                      aria-label={`${acao} ${nome}`}
                      loading={enviando === c.id}
                      disabled={enviando !== null}
                      onClick={() =>
                        void vincular(
                          c.id,
                          c.versao,
                          deste ? null : cliente.id,
                          deste
                            ? `Cliente desvinculado da comanda ${c.numeroTexto}.`
                            : `Cliente vinculado à comanda ${c.numeroTexto}.`,
                        )
                      }
                    >
                      {acao}
                    </Button>
                  }
                />
              );
            })}
          </LogList>
        ) : null}
      </SectionCard>
      {aviso ? <Notice tone={aviso.tom}>{aviso.texto}</Notice> : null}
    </div>
  );
}
