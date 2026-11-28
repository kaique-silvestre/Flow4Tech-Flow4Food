import { BottomSheet, Button, Chip, Notice, Skeleton, TextField, ToneBadge } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { getRouteApi, Link } from "@tanstack/react-router";
import { useEffect, useRef, useState } from "react";
import { dataBr } from "../agenda/logica";
import { useMesas } from "../comandas/consultas";
import type { Mesa } from "../comandas/tipos";
import { useOnline } from "../fila/conexao";
import { nomeDaMesa } from "../mesas/tipos";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { buscaDeReservas } from "./dia";
import { FolhaDeReserva } from "./FolhaDeReserva";
import {
  agrupar,
  chegadaAntecipada,
  diaDoCalendario,
  mensagemDaReserva,
  quando,
  type Reserva,
  resumoDaEspera,
  SELO,
  textoDePessoas,
} from "./logica";
import "../agenda/agenda.css";
import "../cardapio/importacao.css";
import "../central/central.css";
import "../mesas/mesas.css";
import "./reservas.css";

const rota = getRouteApi("/app/gestao/reservas");
const SEM_PERMISSAO = "Você não tem permissão para ver as reservas.";

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
class Recusado extends Error {}

/** The bookings of one operating day; without a date the server answers its own "today". */
function useReservas(dia: string | undefined, enabled: boolean) {
  return useQuery<Reserva[]>({
    queryKey: ["reservas", dia ?? "hoje"],
    enabled,
    refetchInterval: 15_000,
    queryFn: async () => {
      const { data, response } = await api.GET("/reservas", { params: { query: dia ? { dia } : {} } });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("reservas");
      }

      return data.map((r) => ({ ...(r as unknown as Reserva), pessoas: Number(r.pessoas) }));
    },
  });
}

type Acao = "chegou" | "cancelar" | "nao-compareceu";

const ROTAS = {
  chegou: "/reservas/{reservaId}/chegou",
  cancelar: "/reservas/{reservaId}/cancelar",
  "nao-compareceu": "/reservas/{reservaId}/nao-compareceu",
} as const;

const FEITO: Record<Acao, (nome: string) => string> = {
  chegou: (nome) => `Comanda aberta para ${nome}.`,
  cancelar: (nome) => `Reserva de ${nome} cancelada.`,
  "nao-compareceu": (nome) => `Reserva de ${nome} marcada como não compareceu.`,
};

interface Pedido {
  acao: Acao;
  reserva: Reserva;
}

const dataCurta = (instante: string) =>
  diaDoCalendario(Date.parse(instante)).split("-").reverse().slice(0, 2).join("/");

/** The three moves that cannot be undone and ask first: cancel, no-show, and an arrival long before the booked time. */
function textoDaConfirmacao({ acao, reserva }: Pedido) {
  const { hora } = quando(reserva);
  const quem = `Reserva de ${reserva.nome}, ${textoDePessoas(reserva.pessoas)}, às ${hora}. Não dá para desfazer.`;
  switch (acao) {
    case "chegou":
      return {
        titulo: "Chegada antes da hora",
        descricao: `A reserva de ${reserva.nome} é para ${dataCurta(reserva.horario)} às ${hora}. Marcar agora abre a comanda. Não dá para desfazer.`,
        confirmar: "Abrir comanda agora",
      };
    case "cancelar":
      return { titulo: "Cancelar reserva", descricao: quem, confirmar: "Cancelar reserva" };
    default:
      return { titulo: "Não compareceu", descricao: quem, confirmar: "Marcar não compareceu" };
  }
}

interface Pode {
  gerenciar: boolean;
  chegar: boolean;
  verComanda: boolean;
}

interface LinhaProps {
  reserva: Reserva;
  mesa: string;
  pode: Pode;
  /** The move in flight, on any row: only one at a time. */
  emVoo: Pedido | null;
  falha: string | undefined;
  onChegou: (reserva: Reserva) => void;
  onPedir: (pedido: Pedido) => void;
}

function Linha({ reserva, mesa, pode, emVoo, falha, onChegou, onPedir }: LinhaProps) {
  const { hora, data } = quando(reserva);
  const selo = SELO[reserva.estado];
  const esperando = reserva.estado === "reservada";
  const ocupado = emVoo !== null;
  return (
    <li className="agenda-excecao">
      <b className="f4-num">{data ? `${hora} · ${data}` : hora}</b>
      <div className="reserva-quem">
        <strong>{reserva.nome}</strong>
        <span className="agenda-nota f4-num">
          {[textoDePessoas(reserva.pessoas), mesa, reserva.telefone].filter(Boolean).join(" · ")}
        </span>
        {reserva.observacao ? <span className="agenda-nota">{reserva.observacao}</span> : null}
      </div>
      <ToneBadge tone={selo.tom}>{selo.palavra}</ToneBadge>
      {esperando && (pode.chegar || pode.gerenciar) ? (
        <div className="agenda-acoes">
          {pode.chegar ? (
            <Button
              variant="secondary"
              aria-label={`Chegou, ${reserva.nome}`}
              loading={emVoo?.acao === "chegou" && emVoo.reserva.id === reserva.id}
              disabled={ocupado}
              onClick={() => onChegou(reserva)}
            >
              Chegou
            </Button>
          ) : null}
          {pode.gerenciar ? (
            <>
              <Button
                variant="secondary"
                aria-label={`Não compareceu, ${reserva.nome}`}
                disabled={ocupado}
                onClick={() => onPedir({ acao: "nao-compareceu", reserva })}
              >
                Não compareceu
              </Button>
              <Button
                variant="secondary"
                aria-label={`Cancelar reserva de ${reserva.nome}`}
                disabled={ocupado}
                onClick={() => onPedir({ acao: "cancelar", reserva })}
              >
                Cancelar
              </Button>
            </>
          ) : null}
        </div>
      ) : null}
      {reserva.comandaId && pode.verComanda ? (
        <Link
          to="/salao/comanda/$comandaId"
          params={{ comandaId: reserva.comandaId }}
          className="f4-btn imp-link"
          data-variant="secondary"
          aria-label={`Ver comanda de ${reserva.nome}`}
        >
          Ver comanda
        </Link>
      ) : null}
      {falha ? <Notice tone="error">{falha}</Notice> : null}
    </li>
  );
}

const nomeDaReservada = (mesaId: string | null, mesas: readonly Mesa[]) => {
  if (mesaId === null) {
    return "Sem mesa";
  }

  const mesa = mesas.find((m) => m.id === mesaId);
  return mesa ? nomeDaMesa(mesa) : "Com mesa";
};

/**
 * Reservations at /gestao/reservas: the bookings of one operating day, "Nova reserva", "Chegou" (the booking becomes a comanda), cancel and no-show. The server decides everything (overlap,
 * opening hours, permission); this screen collects, shows and words the answers. The API has no edit of a booking.
 * No prototype screen exists: designed from DESIGN.md with the agenda's and the central's pieces.
 */
export function ReservasPage() {
  const permissoes = usePermissoes();
  const podeVer = permissoes.carregado && permissoes.pode("reserva:ver");
  const { dia } = rota.useSearch();
  const navigate = rota.useNavigate();
  const queryClient = useQueryClient();
  const consulta = useReservas(dia, podeVer);
  const mesas = useMesas(podeVer && permissoes.pode("mesa:ver"));
  const online = useOnline();
  // What the date field holds while the person types (the address only takes a whole, real date).
  const [digitado, setDigitado] = useState(dia ?? "");
  const [nova, setNova] = useState(false);
  const [pedido, setPedido] = useState<Pedido | null>(null);
  const [emVoo, setEmVoo] = useState<Pedido | null>(null);
  const [falha, setFalha] = useState<{ id: string; texto: string } | null>(null);
  const [aviso, setAviso] = useState<{ tom: "info" | "error"; texto: string } | null>(null);

  useEffect(() => {
    setDigitado(dia ?? "");
  }, [dia]);

  // The sheets have no Radix trigger, so nothing returns the focus by itself: remember who opened the layer.
  const abriuDe = useRef<HTMLElement | null>(null);
  const lembrarFoco = () => {
    abriuDe.current = document.activeElement as HTMLElement | null;
  };
  const comCamada = nova || pedido !== null;
  useEffect(() => {
    if (comCamada) {
      return;
    }

    const timer = window.setTimeout(() => abriuDe.current?.focus());
    return () => window.clearTimeout(timer);
  }, [comCamada]);

  if (permissoes.carregado && !permissoes.pode("reserva:ver")) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  if (consulta.error instanceof Recusado) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  const pode: Pode = {
    gerenciar: permissoes.pode("reserva:gerenciar"),
    // Arriving opens a comanda, so the server asks for both.
    chegar: permissoes.pode("reserva:chegou") && permissoes.pode("comanda:abrir"),
    verComanda: permissoes.pode("comanda:ver"),
  };
  const listaDeMesas = mesas.data ?? [];

  const atualizar = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: ["reservas"] }),
      queryClient.invalidateQueries({ queryKey: ["mesas"] }),
    ]);

  function irPara(outro: string | undefined) {
    setAviso(null);
    setFalha(null);
    void navigate({ search: outro ? { dia: outro } : {}, replace: true });
  }

  async function agir(alvo: Pedido) {
    const { acao, reserva } = alvo;
    setAviso(null);
    setFalha(null);
    setEmVoo(alvo);
    try {
      const { data, error, response } = await api.POST(ROTAS[acao], {
        params: { path: { reservaId: reserva.id } },
      });
      if (data) {
        setPedido(null);
        if (acao === "chegou" && data.comandaId) {
          // The comandas kept in memory do not have the new one: its screen would call it closed.
          await queryClient.resetQueries({ queryKey: ["comandas"] });
          void atualizar();
          if (pode.verComanda) {
            await navigate({ to: "/salao/comanda/$comandaId", params: { comandaId: data.comandaId } });
            return;
          }
        } else {
          await atualizar();
        }

        setAviso({ tom: "info", texto: FEITO[acao](reserva.nome) });
      } else {
        const recusa = mensagemDaReserva(acao, response.status, (error as { codigo?: string } | undefined)?.codigo, {
          mesa: nomeDaReservada(reserva.mesaId, listaDeMesas),
          hora: quando(reserva).hora,
        });
        if (recusa.encerrada) {
          setPedido(null);
          setAviso({ tom: "error", texto: recusa.texto });
        } else {
          setFalha({ id: reserva.id, texto: recusa.texto });
        }

        await atualizar();
      }
    } catch {
      // Repeating is safe: the server answers a move already made with the same booking.
      setFalha({ id: reserva.id, texto: "Sem conexão. Tente de novo quando o sinal voltar." });
    } finally {
      setEmVoo(null);
    }
  }

  async function criada(reserva: Reserva) {
    setNova(false);
    setAviso({
      tom: "info",
      texto: `Reserva de ${reserva.nome} feita para ${dataCurta(reserva.horario)} às ${quando(reserva).hora}.`,
    });
    await atualizar();
    // "Hoje" is the server's operating day: only its answer says whether the new booking belongs to the day on screen.
    const naTela = queryClient.getQueryData<Reserva[]>(["reservas", dia ?? "hoje"]);
    if (!naTela?.some((r) => r.id === reserva.id)) {
      await navigate({ search: { dia: reserva.diaOperacional }, replace: true });
    }
  }

  const grupos = agrupar(consulta.data ?? []);
  const confirmacao = pedido ? textoDaConfirmacao(pedido) : null;
  const enviandoPedido = pedido !== null && emVoo?.reserva.id === pedido.reserva.id;

  function grupo(titulo: string, lista: readonly Reserva[]) {
    if (lista.length === 0) {
      return null;
    }

    return (
      <div>
        <h4 className="mesas-area">{titulo}</h4>
        <ul className="agenda-lista" aria-label={titulo}>
          {lista.map((reserva) => (
            <Linha
              key={reserva.id}
              reserva={reserva}
              mesa={nomeDaReservada(reserva.mesaId, listaDeMesas)}
              pode={pode}
              emVoo={emVoo}
              falha={pedido === null && falha?.id === reserva.id ? falha.texto : undefined}
              onChegou={(r) => {
                const alvo: Pedido = { acao: "chegou", reserva: r };
                if (chegadaAntecipada(r, Date.now())) {
                  lembrarFoco();
                  setFalha(null);
                  setPedido(alvo);
                } else {
                  void agir(alvo);
                }
              }}
              onPedir={(alvo) => {
                lembrarFoco();
                setFalha(null);
                setPedido(alvo);
              }}
            />
          ))}
        </ul>
      </div>
    );
  }

  return (
    <section className="agenda" aria-labelledby="reservas-titulo">
      <div className="agenda-linha">
        <h2 id="reservas-titulo" className="agenda-titulo reserva-quem">
          Reservas
        </h2>
        {pode.gerenciar ? (
          <Button
            onClick={() => {
              lembrarFoco();
              setAviso(null);
              setNova(true);
            }}
          >
            Nova reserva
          </Button>
        ) : null}
      </div>

      <div className="central-filtros">
        <Chip selected={dia === undefined} onClick={() => irPara(undefined)}>
          Hoje
        </Chip>
        <TextField
          label="Outro dia"
          type="date"
          value={digitado}
          onChange={(e) => {
            setDigitado(e.target.value);
            const valido = buscaDeReservas({ dia: e.target.value }).dia;
            if (valido) {
              irPara(valido);
            }
          }}
        />
      </div>

      {!online ? <Notice tone="info">Sem conexão. A lista pode estar desatualizada.</Notice> : null}
      {aviso ? <Notice tone={aviso.tom}>{aviso.texto}</Notice> : null}

      <h3 className="agenda-subtitulo">{dia ? dataBr(dia) : "Hoje"}</h3>

      {consulta.isPending ? <Skeleton rows={4} label="Carregando as reservas" /> : null}

      {consulta.isError && consulta.data === undefined ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar as reservas.
        </Notice>
      ) : null}

      {consulta.data?.length === 0 ? (
        <p className="agenda-nota">
          {dia ? "Nenhuma reserva neste dia." : "Nenhuma reserva para hoje."}
          {pode.gerenciar && !dia ? " Use Nova reserva para marcar a primeira." : ""}
        </p>
      ) : null}

      {grupos.aguardando.length > 0 ? <p className="agenda-nota f4-num">{resumoDaEspera(grupos.aguardando)}</p> : null}
      {grupo("Aguardando", grupos.aguardando)}
      {grupo("Encerradas", grupos.encerradas)}

      {nova ? (
        <FolhaDeReserva
          dia={dia}
          mesas={listaDeMesas}
          onClose={() => setNova(false)}
          onCriada={(r) => void criada(r)}
        />
      ) : null}

      <BottomSheet
        open={pedido !== null}
        onOpenChange={(aberta) => {
          if (!aberta && !enviandoPedido) {
            setPedido(null);
            setFalha(null);
          }
        }}
        title={confirmacao?.titulo ?? ""}
        description={confirmacao?.descricao}
        error={pedido && falha?.id === pedido.reserva.id ? falha.texto : undefined}
        loading={enviandoPedido}
        footer={
          <>
            <Button
              variant="secondary"
              disabled={enviandoPedido}
              onClick={() => {
                setPedido(null);
                setFalha(null);
              }}
            >
              Voltar
            </Button>
            <Button loading={enviandoPedido} onClick={() => pedido && void agir(pedido)}>
              {confirmacao?.confirmar}
            </Button>
          </>
        }
      />
    </section>
  );
}
