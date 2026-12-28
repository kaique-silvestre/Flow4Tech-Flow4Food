import type { components } from "@flow4tech/api-client";
import { Button, formatBRL, Notice } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useRouter } from "@tanstack/react-router";
import { useState } from "react";
import { SEM_PERMISSAO } from "../cardapio/dados";
import { useOnline } from "../fila/conexao";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";

export type Proposta = components["schemas"]["PropostaDoAssistenteDto"];

const PASSOU = "Este cartão passou do tempo. Nada foi gravado.";
/** Why it was not done, by the code of the server. */
const RECUSAS: Record<string, string> = {
  vencida: PASSOU,
  mudou: "A comanda, o preparo ou um preço mudou depois deste cartão. Nada foi gravado.",
  descartada: "Cancelado. Nada foi gravado.",
  "abrir-antes": "Confirme primeiro a abertura da comanda.",
  "nao-permitida": "Seu acesso ou uma escolha da casa mudou. Nada foi gravado.",
  "fora-do-horario": "A casa está fora do horário de funcionamento. Nada foi gravado.",
  "sem-estoque": "O estoque não cobre mais estes itens. Nada foi gravado.",
  "acima-do-limite": "Este desconto passa do seu limite. Nada foi gravado.",
  indisponivel: "Um produto ou opção saiu do cardápio. Nada foi gravado.",
};
/** These end the card: the way on is to ask again. */
const ACABOU = new Set(["vencida", "mudou"]);

const reais = (centavos: number | string) => formatBRL(Number(centavos));

interface Props {
  proposta: Proposta;
  /** The answer is still being written, or the card it waits for was not confirmed yet. */
  esperar: "resposta" | "abertura" | null;
  onMudou: (nova: Proposta) => void;
  onPedirDeNovo: () => void;
}

/** What the assistant prepared, as the server wrote it. Only a tap here does it, always asked to the server at once: it never goes to the queue of what waits for the connection. Reference: prototipos/index.html (.ai-card). */
export function CartaoDaAcao({ proposta: p, esperar, onMudou, onPedirDeNovo }: Props) {
  const cliente = useQueryClient();
  const router = useRouter();
  const online = useOnline();
  const { pode } = usePermissoes();
  const [enviando, setEnviando] = useState<"confirmar" | "descartar" | null>(null);
  const [recusa, setRecusa] = useState<string | null>(null);

  async function enviar(acao: "confirmar" | "descartar") {
    setEnviando(acao);
    setRecusa(null);
    try {
      const alvo = { params: { path: { propostaId: p.id } } };
      const { data, error, response } =
        acao === "confirmar"
          ? await api.POST("/assistente/propostas/{propostaId}/confirmar", alvo)
          : await api.POST("/assistente/propostas/{propostaId}/descartar", alvo);
      if (data) {
        onMudou(data);
        if (data.estado === "confirmada") {
          // Tables, comandas, kitchen, stock: whatever is on the screen beside the chat is read again.
          void cliente.invalidateQueries({ predicate: ({ queryKey }) => queryKey[0] !== "assistente" });
        }

        return;
      }

      const codigo = (error as { codigo?: string } | undefined)?.codigo ?? "";
      if (response.status === 404 || ACABOU.has(codigo)) {
        onMudou({ ...p, estado: "vencida" });
      }

      setRecusa(
        response.status === 403 ? SEM_PERMISSAO : (RECUSAS[codigo] ?? (response.status === 404 ? PASSOU : FALHOU)),
      );
    } catch {
      setRecusa(acao === "confirmar" ? FALHOU : "Sem conexão. Tente de novo.");
    } finally {
      setEnviando(null);
    }
  }

  const antes = Number(p.antesCentavos ?? 0);
  // "Cancelar" on the card that cancels an item would read as the thing itself.
  const cancelaItem = p.acao === "cancelar_item";
  return (
    <section className="cv-cartao" aria-label={`${p.titulo}: ${p.comanda}`} data-estado={p.estado}>
      <h3>{p.titulo}</h3>
      <p className="cv-alvo">{p.comanda}</p>
      {p.itens.length > 0 ? (
        <ul>
          {p.itens.map((i, n) => (
            // biome-ignore lint/suspicious/noArrayIndexKey: the lines of a card never change.
            <li key={n}>
              <span>
                {Number(i.quantidade) === 0 ? i.nome : `${i.quantidade}x ${i.nome}`}
                {i.detalhe ? <small>{i.detalhe}</small> : null}
              </span>
              <b>{reais(i.valorCentavos)}</b>
            </li>
          ))}
        </ul>
      ) : null}
      {p.motivo ? <p className="cv-nota">Motivo: {p.motivo}</p> : null}
      {p.depoisCentavos == null ? null : (
        <p className="cv-conta">
          <span>Conta com a taxa</span>
          <b>{antes > 0 ? `${reais(antes)} → ${reais(p.depoisCentavos)}` : reais(p.depoisCentavos)}</b>
        </p>
      )}
      {p.estado === "pendente"
        ? p.avisos.map((a) => (
            <Notice key={a} tone="info">
              {a}
            </Notice>
          ))
        : null}
      <div role="status">
        {p.estado === "confirmada" ? <p className="cv-feito">✓ Feito.</p> : null}
        {p.estado === "descartada" ? (
          <p className="cv-nota">{cancelaItem ? "O item continua na comanda." : RECUSAS["descartada"]}</p>
        ) : null}
        {p.estado === "vencida" && !recusa ? <p className="cv-nota">{PASSOU}</p> : null}
        {recusa ? <Notice tone="warning">{recusa}</Notice> : null}
        {p.estado === "pendente" && !online ? (
          <p className="cv-nota">Sem conexão. Confirme quando ela voltar.</p>
        ) : p.estado === "pendente" && esperar === "abertura" ? (
          <p className="cv-nota">{RECUSAS["abrir-antes"]}</p>
        ) : null}
      </div>
      {p.estado === "pendente" ? (
        <div className="cv-botoes">
          <Button
            loading={enviando === "confirmar"}
            disabled={esperar !== null || !online || enviando !== null}
            onClick={() => void enviar("confirmar")}
          >
            Confirmar
          </Button>
          <Button
            variant="secondary"
            loading={enviando === "descartar"}
            disabled={esperar === "resposta" || !online || enviando !== null}
            onClick={() => void enviar("descartar")}
          >
            {cancelaItem ? "Não cancelar" : "Cancelar"}
          </Button>
        </div>
      ) : null}
      {p.estado === "vencida" && esperar !== "resposta" ? (
        <Button variant="ghost" size="sm" onClick={onPedirDeNovo}>
          Pedir de novo
        </Button>
      ) : null}
      {p.estado === "confirmada" && pode("comanda:ver") ? (
        <Button
          variant="secondary"
          size="sm"
          onClick={() => void router.navigate({ to: "/salao/comanda/$comandaId", params: { comandaId: p.comandaId } })}
        >
          Ver comanda
        </Button>
      ) : null}
    </section>
  );
}

/** The answer may have been lost after it was done; a second tap finds it done and never repeats it. */
const FALHOU = "Não deu para saber se gravou. Toque em Confirmar de novo: ele nunca grava duas vezes.";
