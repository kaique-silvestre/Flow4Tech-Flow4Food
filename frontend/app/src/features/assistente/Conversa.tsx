import { BottomSheet, Button, EmptyState, Icon, Notice, Skeleton } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { Link, useRouter } from "@tanstack/react-router";
import { type FormEvent, type KeyboardEvent, useEffect, useRef, useState } from "react";
import { gravar } from "../cozinha/dados";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { CartaoDaAcao } from "./CartaoDaAcao";
import { acabouOUso, CHAVE_DAS_CONVERSAS, motivoDaFalha, useConversa, useConversas } from "./conversas";
import "./assistente.css";

/** Ways to start. A question about the house shows only to who may see its answer. */
const SUGESTOES: readonly (readonly [string, string | null])[] = [
  ["Quanto vendi ontem?", "relatorio:ver-vendas"],
  ["Que mesas estão abertas?", "comanda:ver"],
  ["O que está acabando?", "estoque:alerta-receber"],
  ["Como fecho o caixa?", null],
  ["Como cancelo um item?", null],
  ["O que faço sem internet?", null],
];
const quando = new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "short", hour: "2-digit", minute: "2-digit" });

interface Props {
  /** False: there is no AI yet, and this person may set it up. */
  pronto: boolean;
  /** The conversation on the screen; null is a new one. */
  conversa: string | null;
  onConversa: (id: string | null) => void;
  onFechar: () => void;
}

/** The chat with the assistant, the same in the side panel and on the whole screen of the phone. Whatever the assistant writes is shown as plain text. Reference: prototipos/index.html (.ai-p). */
export function Conversa({ pronto, conversa, onConversa, onFechar }: Props) {
  const [lista, setLista] = useState(false);
  const { trocas, respondendo, carregando, falhou, perguntar, mudarProposta, parar, trocar } = useConversa(
    conversa,
    onConversa,
  );
  const { pode } = usePermissoes();
  const router = useRouter();
  const campo = useRef<HTMLTextAreaElement>(null);
  const fim = useRef<HTMLDivElement>(null);
  const ultima = trocas.at(-1);

  useEffect(() => campo.current?.focus(), []);
  // biome-ignore lint/correctness/useExhaustiveDependencies: follows the text as it grows.
  useEffect(() => {
    // In braces: newer browsers answer with a promise, which React would take for the cleanup.
    fim.current?.scrollIntoView?.({ block: "end" });
  }, [trocas.length, ultima?.resposta, ultima?.propostas.length, ultima?.estado]);

  function enviar(e?: FormEvent) {
    e?.preventDefault();
    const texto = campo.current?.value.trim();
    if (campo.current && texto && !respondendo) {
      campo.current.value = "";
      void perguntar(texto);
    }
  }

  function abrir(id: string | null) {
    trocar(id);
    setLista(false);
  }

  return (
    <>
      <header className="cv-topo">
        <h2>{lista ? "Conversas" : "Assistente"}</h2>
        {pronto ? (
          <>
            <Button variant="ghost" size="sm" onClick={() => setLista(!lista)}>
              {lista ? "Voltar" : "Conversas"}
            </Button>
            <Button
              variant="ghost"
              iconOnly
              aria-label="Nova conversa"
              title="Nova conversa"
              onClick={() => abrir(null)}
            >
              <Icon name="plus" size={18} />
            </Button>
          </>
        ) : null}
        <Button variant="ghost" iconOnly aria-label="Fechar assistente" title="Fechar" onClick={onFechar}>
          <Icon name="x" size={18} />
        </Button>
      </header>
      {!pronto ? (
        <EmptyState
          plain
          title="O assistente está desligado"
          action={
            <Link to="/gestao/agenda/assistente" className="f4-btn" data-variant="primary">
              Configurar
            </Link>
          }
        >
          Ele responde sobre os dados da casa e ensina a usar o sistema. Para ligar, use a chave da sua conta de IA.
        </EmptyState>
      ) : lista ? (
        <Lista onAbrir={abrir} onApagada={(id) => id === conversa && trocar(null)} />
      ) : (
        <>
          <div className="cv-falas" role="log" aria-label="Conversa" aria-busy={respondendo}>
            {carregando ? <Skeleton rows={3} label="Carregando a conversa" /> : null}
            {falhou ? <Notice tone="error">Não foi possível abrir esta conversa.</Notice> : null}
            {trocas.length === 0 && !carregando ? (
              <div className="cv-comeco">
                <p>Pergunte sobre os dados da casa ou como fazer algo.</p>
                {SUGESTOES.filter(([, permissao]) => permissao === null || pode(permissao))
                  .slice(0, 4)
                  .map(([s]) => (
                    <Button key={s} variant="secondary" size="sm" onClick={() => void perguntar(s)}>
                      {s}
                    </Button>
                  ))}
              </div>
            ) : null}
            {trocas.map((t) => (
              <div key={t.id || "nova"} className="cv-troca">
                <p className="cv-pergunta">{t.pergunta}</p>
                {t.resposta ? <p className="cv-resposta">{t.resposta}</p> : null}
                {t.propostas.map((p) => (
                  <CartaoDaAcao
                    key={p.id}
                    proposta={p}
                    esperar={
                      respondendo
                        ? "resposta"
                        : trocas.some((o) => o.propostas.some((m) => m.id === p.dependeDe && m.estado === "pendente"))
                          ? "abertura"
                          : null
                    }
                    onMudou={mudarProposta}
                    onPedirDeNovo={() => void perguntar(t.pergunta)}
                  />
                ))}
                {t.telas.map(({ nome, caminho }) => (
                  <Button key={caminho} variant="secondary" size="sm" onClick={() => router.history.push(caminho)}>
                    Abrir {nome}
                  </Button>
                ))}
                {t.estado === "andamento" && !t.resposta ? <p className="cv-nota">Pensando…</p> : null}
                {t.estado === "interrompida" ? <p className="cv-nota">Resposta interrompida.</p> : null}
                {t.estado === "falhou" ? <Notice tone="warning">{motivoDaFalha(t.falha)}</Notice> : null}
                {t === ultima && (t.estado === "falhou" || t.estado === "interrompida") && !acabouOUso(t.falha) ? (
                  <Button variant="ghost" size="sm" onClick={() => void perguntar(t.pergunta)}>
                    Perguntar de novo
                  </Button>
                ) : null}
              </div>
            ))}
            <div ref={fim} />
          </div>
          <form className="cv-form" onSubmit={enviar}>
            <textarea
              ref={campo}
              className="f4-input"
              rows={2}
              maxLength={2000}
              aria-label="Mensagem para o assistente"
              placeholder="Pergunte algo…"
              onKeyDown={(e: KeyboardEvent) => {
                if (e.key === "Enter" && !e.shiftKey && !e.nativeEvent.isComposing) {
                  e.preventDefault();
                  enviar();
                }
              }}
            />
            {respondendo ? (
              <Button variant="secondary" onClick={parar}>
                Parar
              </Button>
            ) : (
              <Button type="submit">Enviar</Button>
            )}
          </form>
          <p className="cv-nota">O assistente pode errar. Confira antes de agir.</p>
        </>
      )}
    </>
  );
}

function Lista({ onAbrir, onApagada }: { onAbrir: (id: string) => void; onApagada: (id: string) => void }) {
  const cliente = useQueryClient();
  const consulta = useConversas();
  const [apagar, setApagar] = useState<string | null>(null);
  const [falha, setFalha] = useState<string | null>(null);

  async function confirmar(id: string) {
    const erro = await gravar(() =>
      api.DELETE("/assistente/conversas/{conversaId}", { params: { path: { conversaId: id } } }),
    );
    setFalha(erro);
    if (erro === null) {
      setApagar(null);
      onApagada(id);
      void cliente.invalidateQueries({ queryKey: CHAVE_DAS_CONVERSAS });
    }
  }

  return (
    <div className="cv-falas">
      {consulta.isPending ? <Skeleton rows={3} label="Carregando as conversas" /> : null}
      {consulta.isError ? <Notice tone="error">Não foi possível carregar as conversas.</Notice> : null}
      {consulta.data?.length === 0 ? <EmptyState plain title="Nenhuma conversa guardada" /> : null}
      <ul className="cv-lista">
        {consulta.data?.map((c) => (
          <li key={c.id}>
            <button type="button" onClick={() => onAbrir(c.id)}>
              <span>{c.titulo}</span>
              <small>{quando.format(new Date(c.usadaEm))}</small>
            </button>
            <Button variant="ghost" size="sm" aria-label={`Apagar: ${c.titulo}`} onClick={() => setApagar(c.id)}>
              Apagar
            </Button>
          </li>
        ))}
      </ul>
      {apagar ? (
        <BottomSheet
          open
          dialogo
          onOpenChange={() => setApagar(null)}
          title="Apagar esta conversa?"
          description="Não dá para recuperar depois."
          error={falha ?? undefined}
          footer={
            <>
              <Button variant="secondary" onClick={() => setApagar(null)}>
                Cancelar
              </Button>
              <Button onClick={() => void confirmar(apagar)}>Apagar</Button>
            </>
          }
        />
      ) : null}
    </div>
  );
}
