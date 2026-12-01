import {
  BottomSheet,
  Button,
  Chip,
  type Column,
  DataTable,
  EmptyState,
  Notice,
  Skeleton,
  StatCard,
  StatGrid,
  TextField,
  ToneBadge,
  useFaixa,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { getRouteApi, Link } from "@tanstack/react-router";
import { useEffect, useState } from "react";
import { dataBr } from "../agenda/logica";
import { useMesas } from "../comandas/consultas";
import type { Mesa } from "../comandas/tipos";
import { useOnline, useTelaQuePodeDesatualizar } from "../fila/conexao";
import { nomeDaMesa } from "../mesas/tipos";
import { TituloDaTela } from "../pagina/titulo";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { Recusado, useReservas } from "./consultas";
import { buscaDeReservas } from "./dia";
import { aVista, FolhaDeReserva } from "./FolhaDeReserva";
import { useCaixaEstreita } from "./largura";
import {
  agrupar,
  chegadaAntecipada,
  contarPorEstado,
  diaDoCalendario,
  type EstadoDaReserva,
  mensagemDaReserva,
  quando,
  type Reserva,
  resumoDaEspera,
  SELO,
  textoDePessoas,
} from "./logica";
import "./reservas.css";

const rota = getRouteApi("/app/gestao/reservas");
const SEM_PERMISSAO = "Você não tem permissão para ver as reservas.";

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

interface DaReserva {
  reserva: Reserva;
  pode: Pode;
  /** The move in flight, on any row: only one at a time. */
  emVoo: Pedido | null;
  onChegou: (reserva: Reserva) => void;
  onPedir: (pedido: Pedido) => void;
}

/** What may be done with a booking: receive, no-show and cancel while it waits, the way to its comanda after. */
function Acoes({ reserva, pode, emVoo, onChegou, onPedir }: DaReserva) {
  const esperando = reserva.estado === "reservada" && (pode.chegar || pode.gerenciar);
  const comanda = pode.verComanda ? reserva.comandaId : null;
  const ocupado = emVoo !== null;
  if (!esperando && !comanda) {
    return null;
  }

  return (
    <div className="reservas-acoes">
      {esperando && pode.chegar ? (
        <Button
          size="sm"
          aria-label={`Chegou, ${reserva.nome}`}
          loading={emVoo?.acao === "chegou" && emVoo.reserva.id === reserva.id}
          disabled={ocupado}
          onClick={() => onChegou(reserva)}
        >
          Chegou
        </Button>
      ) : null}
      {esperando && pode.gerenciar ? (
        <>
          <Button
            variant="ghost"
            size="sm"
            aria-label={`Não compareceu, ${reserva.nome}`}
            disabled={ocupado}
            onClick={() => onPedir({ acao: "nao-compareceu", reserva })}
          >
            Não compareceu
          </Button>
          <Button
            variant="ghost"
            size="sm"
            aria-label={`Cancelar reserva de ${reserva.nome}`}
            disabled={ocupado}
            onClick={() => onPedir({ acao: "cancelar", reserva })}
          >
            Cancelar
          </Button>
        </>
      ) : null}
      {comanda ? (
        <Link
          to="/salao/comanda/$comandaId"
          params={{ comandaId: comanda }}
          className="f4-btn reservas-ver"
          data-variant="secondary"
          data-size="sm"
          aria-label={`Ver comanda de ${reserva.nome}`}
        >
          Ver comanda
        </Link>
      ) : null}
    </div>
  );
}

/** A refusal of a move, under the booking it speaks about. */
function Falha({ texto }: { texto: string | undefined }) {
  return texto ? (
    <div ref={aVista}>
      <Notice tone="error">{texto}</Notice>
    </div>
  ) : null;
}

const juntar = (...partes: (string | null)[]) => partes.filter(Boolean).join(" · ");

/** A phone number never breaks in the middle: its spaces do not wrap. */
const inteiro = (telefone: string | null) => telefone?.replaceAll(" ", "\u00a0") ?? null;

/** The phone: one card per booking. */
function Cartao({ mesa, falha, ...props }: DaReserva & { mesa: string; falha: string | undefined }) {
  const { reserva } = props;
  const { hora, data } = quando(reserva);
  const selo = SELO[reserva.estado];
  return (
    <li className="reservas-cartao">
      <div className="reservas-topo">
        <b className="f4-num">{data ? `${hora} · ${data}` : hora}</b>
        <strong>{reserva.nome}</strong>
        <ToneBadge tone={selo.tom}>{selo.palavra}</ToneBadge>
      </div>
      <span className="reservas-nota f4-num">
        {juntar(textoDePessoas(reserva.pessoas), mesa, inteiro(reserva.telefone))}
      </span>
      {reserva.observacao ? <span className="reservas-nota">{reserva.observacao}</span> : null}
      <Acoes {...props} />
      <Falha texto={falha} />
    </li>
  );
}

interface TabelaProps extends Omit<DaReserva, "reserva"> {
  reservas: readonly Reserva[];
  mesaDe: (reserva: Reserva) => string;
  falhaDe: (reserva: Reserva) => string | undefined;
}

/** Under this width of the screen's box the table (624px at its narrowest) scrolls sideways with its actions out of sight: the cards take its place. */
const LARGURA_DA_TABELA = 640;

/** Tablet and computer: the bookings in a table. In a narrow box the people, table and phone columns fold under the name. */
function Tabela({ reservas, mesaDe, falhaDe, ...props }: TabelaProps) {
  const colunas: Column<Reserva>[] = [
    {
      key: "horario",
      header: "Horário",
      className: "reservas-hora",
      cell: (r) => {
        // Past midnight the date goes under the time, so the column stays narrow.
        const { hora, data } = quando(r);
        return (
          <>
            <b className="f4-num">{hora}</b>
            {data ? <small className="f4-num">{data}</small> : null}
          </>
        );
      },
    },
    {
      key: "nome",
      header: "Nome",
      className: "reservas-nome",
      cell: (r) => (
        <>
          <strong>{r.nome}</strong>
          <small className="reservas-junto f4-num">
            {juntar(textoDePessoas(r.pessoas), mesaDe(r), inteiro(r.telefone))}
          </small>
          {r.observacao ? <small>{r.observacao}</small> : null}
          <Falha texto={falhaDe(r)} />
        </>
      ),
    },
    { key: "pessoas", header: "Pessoas", align: "end", className: "reservas-col", cell: (r) => r.pessoas },
    { key: "mesa", header: "Mesa", className: "reservas-col reservas-inteiro", cell: mesaDe },
    { key: "telefone", header: "Telefone", className: "reservas-col reservas-inteiro", cell: (r) => r.telefone },
    {
      key: "situacao",
      header: "Situação",
      cell: (r) => <ToneBadge tone={SELO[r.estado].tom}>{SELO[r.estado].palavra}</ToneBadge>,
    },
    {
      key: "acoes",
      header: <span className="f4-visually-hidden">Ações</span>,
      align: "end",
      cell: (r) => <Acoes reserva={r} {...props} />,
    },
  ];
  return (
    <div className="reservas-tabela">
      <DataTable caption="Reservas" columns={colunas} rows={reservas} rowKey={(r) => r.id} tall />
    </div>
  );
}

const FILTROS: readonly { valor: EstadoDaReserva | ""; rotulo: string }[] = [
  { valor: "", rotulo: "Todas" },
  { valor: "reservada", rotulo: "Aguardando" },
  { valor: "chegou", rotulo: "Chegaram" },
  { valor: "cancelada", rotulo: "Canceladas" },
  { valor: "nao-compareceu", rotulo: "Não compareceram" },
];

/** The four indicators of the day, counted over the list on screen. */
function Indicadores({ reservas }: { reservas: readonly Reserva[] }) {
  const quantas = contarPorEstado(reservas);
  const pessoas = agrupar(reservas).aguardando.reduce((soma, r) => soma + r.pessoas, 0);
  const faltas = quantas["nao-compareceu"];
  return (
    <StatGrid label="Resumo do dia">
      <StatCard
        label="Aguardando"
        value={quantas.reservada}
        note={`de ${reservas.length} ${reservas.length === 1 ? "reserva" : "reservas"}`}
      />
      <StatCard label="Pessoas esperadas" value={pessoas} note="nas reservas que aguardam" />
      <StatCard label="Chegaram" value={quantas.chegou} note="com comanda aberta na chegada" />
      <StatCard
        label="Canceladas ou não vieram"
        value={quantas.cancelada + faltas}
        note={`${quantas.cancelada} ${quantas.cancelada === 1 ? "cancelada" : "canceladas"}, ${faltas} sem comparecer`}
      />
    </StatGrid>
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
 * No prototype screen exists: the prototype's page header, indicators, chips, table and window; on the phone and in a narrow box, one card per booking.
 */
export function ReservasPage() {
  const permissoes = usePermissoes();
  const celular = useFaixa() === "celular";
  const unidade = useContextoDaSessao()?.unidade;
  const podeVer = permissoes.carregado && permissoes.pode("reserva:ver");
  const { dia } = rota.useSearch();
  const navigate = rota.useNavigate();
  const queryClient = useQueryClient();
  const consulta = useReservas(dia, podeVer);
  const mesas = useMesas(podeVer && permissoes.pode("mesa:ver"));
  const online = useOnline();
  // The moves are not queued: with a list on screen and no connection, the banner says it may be old.
  useTelaQuePodeDesatualizar(consulta.data === undefined ? null : "A lista pode estar desatualizada.");
  const [medir, estreita] = useCaixaEstreita(LARGURA_DA_TABELA);
  // What the date field holds while the person types (the address only takes a whole, real date).
  const [digitado, setDigitado] = useState(dia ?? "");
  const [nova, setNova] = useState(false);
  const [pedido, setPedido] = useState<Pedido | null>(null);
  const [emVoo, setEmVoo] = useState<Pedido | null>(null);
  const [falha, setFalha] = useState<{ id: string; texto: string } | null>(null);
  const [aviso, setAviso] = useState<{ tom: "info" | "error"; texto: string } | null>(null);
  const [filtro, setFiltro] = useState<EstadoDaReserva | "">("");

  useEffect(() => {
    setDigitado(dia ?? "");
  }, [dia]);

  if (permissoes.carregado && !permissoes.pode("reserva:ver")) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  if (consulta.error instanceof Recusado) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  // Offline with nothing read yet: say so, not an endless load.
  const semLeitura = !online && consulta.data === undefined;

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
    setFiltro("");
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
    // The new booking waits: a filter of another state would hide it.
    setFiltro("");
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

  const reservas = consulta.data ?? [];
  const grupos = agrupar(reservas);
  const confirmacao = pedido ? textoDaConfirmacao(pedido) : null;
  const enviandoPedido = pedido !== null && emVoo?.reserva.id === pedido.reserva.id;
  const diaNaTela = dia ? dataBr(dia) : "Hoje";

  const mesaDe = (reserva: Reserva) => nomeDaReservada(reserva.mesaId, listaDeMesas);
  const falhaDe = (reserva: Reserva) => (pedido === null && falha?.id === reserva.id ? falha.texto : undefined);
  const daLinha = {
    pode,
    emVoo,
    onChegou: (reserva: Reserva) => {
      const alvo: Pedido = { acao: "chegou", reserva };
      if (chegadaAntecipada(reserva, Date.now())) {
        setFalha(null);
        setPedido(alvo);
      } else {
        void agir(alvo);
      }
    },
    onPedir: (alvo: Pedido) => {
      setFalha(null);
      setPedido(alvo);
    },
  };

  function cartoes(titulo: string, lista: readonly Reserva[]) {
    return (
      <ul className="reservas-cartoes" aria-label={titulo}>
        {lista.map((reserva) => (
          <Cartao key={reserva.id} reserva={reserva} mesa={mesaDe(reserva)} falha={falhaDe(reserva)} {...daLinha} />
        ))}
      </ul>
    );
  }

  function grupo(titulo: string, lista: readonly Reserva[]) {
    if (lista.length === 0) {
      return null;
    }

    return (
      <div>
        <h2>{titulo}</h2>
        {cartoes(titulo, lista)}
      </div>
    );
  }

  /** The phone keeps the two groups of cards; from the tablet up, indicators, chips and one table (cards where the table does not fit). */
  function lista() {
    if (celular) {
      return (
        <>
          {grupos.aguardando.length > 0 ? (
            <p className="reservas-nota f4-num">{resumoDaEspera(grupos.aguardando)}</p>
          ) : null}
          {grupo("Aguardando", grupos.aguardando)}
          {grupo("Encerradas", grupos.encerradas)}
        </>
      );
    }

    const quantas = contarPorEstado(reservas);
    // Waiting first, then the closed ones, each by time.
    const mostradas = [...grupos.aguardando, ...grupos.encerradas].filter((r) => !filtro || r.estado === filtro);
    return (
      <>
        <Indicadores reservas={reservas} />
        <div className="reservas-filtros" role="group" aria-label="Situação">
          {FILTROS.map(({ valor, rotulo }) => (
            <Chip
              key={rotulo}
              selected={filtro === valor}
              count={valor ? quantas[valor] : reservas.length}
              onClick={() => setFiltro(valor)}
            >
              {rotulo}
            </Chip>
          ))}
        </div>
        {mostradas.length === 0 ? (
          <EmptyState
            title="Nenhuma reserva com este filtro."
            action={
              <Button variant="secondary" onClick={() => setFiltro("")}>
                Ver todas
              </Button>
            }
          />
        ) : estreita ? (
          cartoes("Reservas", mostradas)
        ) : (
          <Tabela reservas={mostradas} mesaDe={mesaDe} falhaDe={falhaDe} {...daLinha} />
        )}
      </>
    );
  }

  return (
    <section ref={medir} className="reservas" aria-labelledby="reservas-titulo">
      <TituloDaTela
        titleId="reservas-titulo"
        title="Reservas"
        subtitle={celular || !unidade ? diaNaTela : `${unidade} · ${diaNaTela}`}
        actions={
          pode.gerenciar ? (
            <Button
              onClick={() => {
                setAviso(null);
                setNova(true);
              }}
            >
              Nova reserva
            </Button>
          ) : undefined
        }
      />

      <div className="reservas-dia">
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

      {aviso ? <Notice tone={aviso.tom}>{aviso.texto}</Notice> : null}

      {/* The connection banner is the shell's: here only what the empty screen is waiting for. */}
      {semLeitura ? <p className="reservas-nota">As reservas aparecem quando a conexão voltar.</p> : null}

      {consulta.isPending && !semLeitura ? <Skeleton rows={4} label="Carregando as reservas" /> : null}

      {consulta.isError && consulta.data === undefined && !semLeitura ? (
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
        // No second "Nova reserva" here: the one in the header stays the single one of the screen.
        <EmptyState title={dia ? "Nenhuma reserva neste dia." : "Nenhuma reserva para hoje."}>
          {pode.gerenciar && !dia ? "Use Nova reserva para marcar a primeira." : undefined}
        </EmptyState>
      ) : null}

      {reservas.length > 0 ? lista() : null}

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
        trail={confirmacao ? ["Reservas", confirmacao.titulo] : undefined}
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
            <Button variant="danger" loading={enviandoPedido} onClick={() => pedido && void agir(pedido)}>
              {confirmacao?.confirmar}
            </Button>
          </>
        }
      />
    </section>
  );
}
