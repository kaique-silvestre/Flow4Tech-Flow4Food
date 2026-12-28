import {
  BottomSheet,
  Button,
  Chip,
  EmptyState,
  Icon,
  Notice,
  Radio,
  Skeleton,
  Switch,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  useFaixa,
} from "@flow4tech/design-system";
import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { useOnline, useTelaQuePodeDesatualizar } from "../../fila/conexao";
import { TituloDaTela } from "../../pagina/titulo";
import { useFuncionalidades } from "../../sessao/funcionalidades";
import { usePermissoes } from "../../sessao/permissoes";
import { contaDaSessao } from "../../sessao/sessao";
import "./calendario.css";
import { AssinaturaIcal } from "./AssinaturaIcal";
import { ConfiguracaoDeCamadas } from "./ConfiguracaoDeCamadas";
import { DetalheDaOcorrencia } from "./DetalheDaOcorrencia";
import { DetalheDoSistema } from "./DetalheDoSistema";
import {
  alterarItem,
  CHAVE_DA_CONFIGURACAO,
  CHAVE_DO_CALENDARIO,
  carregarConfiguracao,
  carregarItem,
  carregarOcorrencias,
  carregarSistema,
  carregarUnidades,
  concluirTarefa,
  receberLembretes,
} from "./dados";
import { EditorDeItem } from "./EditorDeItem";
import {
  arrastavel,
  CAMADAS,
  type Camada,
  diasEntre,
  type Entrada,
  ESCOPOS,
  type Escopo,
  formularioDo,
  hojeIso,
  type ItemDoCalendario,
  janelaDaVisao,
  type Lembrete,
  mover,
  type Ocorrencia,
  paraCorpo,
  podeMarcar,
  somarDias,
  textoDoLembrete,
  tituloDoPeriodo,
  VISOES,
  type Visao,
} from "./logica";
import { VisaoDeDias } from "./VisaoDeDias";
import { VisaoDoMes } from "./VisaoDoMes";

const PERIODO_DOS_LEMBRETES = 60_000;
const SEM_PERMISSAO = "Você não tem permissão para isso.";

type Painel =
  | { tipo: "detalhe"; ocorrencia: Entrada }
  | {
      tipo: "editor";
      vez: number;
      novo: "evento" | "tarefa";
      existente: { item: ItemDoCalendario; ocorrencia: Ocorrencia } | null;
    };

/**
 * Calendário at /gestao/calendario (prototype `screen=calendario`): events and tasks of the unit and of the organization, in month, week, day and list; a repeating one with its exceptions.
 * Who may see (`calendario:ver`) reads; who manages (`calendario:gerenciar`) creates, edits and deletes; who may tick tasks (`calendario:concluir-tarefa`) does it on their own (a manager on any).
 * Layers of the system (payments, deliveries, receivables, promotions, cash register, subscription, marked notices) are read only, come only for who holds their right and can be turned off by the organization; reminders are polled. Not here: dragging to reschedule and the hour grid of week and day.
 */
export function CalendarioPage() {
  const queryClient = useQueryClient();
  const permissoes = usePermissoes();
  const online = useOnline();
  const celular = useFaixa() === "celular";
  const conta = contaDaSessao();
  const ver = permissoes.carregado && permissoes.pode("calendario:ver");
  const gerencia = permissoes.pode("calendario:gerenciar");
  const concluir = permissoes.pode("calendario:concluir-tarefa");
  const compartilhar = permissoes.pode("calendario:compartilhar");
  const exportar = permissoes.pode("calendario:exportar-ical");
  const configuraCamadas = permissoes.pode("calendario:configurar-camadas");
  const configuraAvisos = permissoes.pode("calendario:configurar-notificacoes");
  const funcionalidades = useFuncionalidades();
  const verFinanceiro =
    funcionalidades.ligadaComCerteza("resultado-de-evento") && permissoes.pode("evento:ver-resultado");
  const [configurando, setConfigurando] = useState(false);
  const [assinando, setAssinando] = useState(false);
  const [escolhida, setEscolhida] = useState<Visao | null>(null);
  const visao: Visao = escolhida ?? (celular ? "lista" : "mes");
  const [ancora, setAncora] = useState(hojeIso);
  const [mostraEventos, setMostraEventos] = useState(true);
  const [mostraTarefas, setMostraTarefas] = useState(true);
  const [soUnidade, setSoUnidade] = useState(false);
  const [arrasto, setArrasto] = useState<{ o: Entrada; dia: string } | null>(null);
  const [escopoDoArrasto, setEscopoDoArrasto] = useState<Escopo>("esta");
  const [movendo, setMovendo] = useState(false);
  const [painel, setPainel] = useState<Painel | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const [marcando, setMarcando] = useState<string | null>(null);
  const [falhaAoMarcar, setFalhaAoMarcar] = useState<string | null>(null);
  const [desligadas, setDesligadas] = useState<readonly Camada[]>([]);
  const [lembretes, setLembretes] = useState<readonly Lembrete[]>([]);
  const hoje = hojeIso();
  const janela = janelaDaVisao(visao, ancora);

  const consulta = useQuery({
    queryKey: [...CHAVE_DO_CALENDARIO, janela.de, janela.ate, soUnidade],
    queryFn: () => carregarOcorrencias(janela.de, janela.ate, soUnidade),
    enabled: ver,
    placeholderData: keepPreviousData,
  });
  const unidades = useQuery({ queryKey: ["calendario", "unidades"], queryFn: carregarUnidades, enabled: ver });
  const configuracao = useQuery({ queryKey: CHAVE_DA_CONFIGURACAO, queryFn: carregarConfiguracao, enabled: ver });
  // What the organization turned off is not offered; the notices layer exists only once some kind was marked.
  const foraDaOrganizacao = configuracao.data?.camadas.filter((c) => !c.mostrar).map((c) => c.camada) ?? [];
  const temMarcador = configuracao.data?.avisos.some((a) => a.mostrar) ?? false;
  const camadasDaPessoa = CAMADAS.filter(
    (c) =>
      permissoes.pode(c.permissao) && !foraDaOrganizacao.includes(c.value) && (c.value !== "avisos" || temMarcador),
  );
  const camadasLigadas = camadasDaPessoa.filter((c) => !desligadas.includes(c.value)).map((c) => c.value);
  const sistema = useQuery({
    queryKey: [...CHAVE_DO_CALENDARIO, "sistema", janela.de, janela.ate, camadasLigadas.join(",")],
    queryFn: () => carregarSistema(janela.de, janela.ate, camadasLigadas),
    enabled: ver && camadasLigadas.length > 0,
    placeholderData: keepPreviousData,
  });

  // Reminders: once on arrival, then every minute; the server hands each over a single time, the screen keeps what it received until dismissed.
  useEffect(() => {
    if (!ver || !online) {
      return;
    }

    let vivo = true;
    const buscar = async () => {
      const novos = await receberLembretes();
      if (vivo && novos.length > 0) {
        setLembretes((antes) => [...antes, ...novos]);
      }
    };
    void buscar();
    const relogio = window.setInterval(() => void buscar(), PERIODO_DOS_LEMBRETES);
    return () => {
      vivo = false;
      window.clearInterval(relogio);
    };
  }, [ver, online]);

  useTelaQuePodeDesatualizar(consulta.data === undefined ? null : "O calendário pode estar desatualizado.");

  if (!online && consulta.data === undefined) {
    return <p>O calendário aparece quando a conexão voltar.</p>;
  }

  if (!permissoes.carregado) {
    return <Skeleton rows={4} label="Carregando o calendário" />;
  }

  if (!ver) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  const nomesDasUnidades = new Map((unidades.data ?? []).map((u) => [u.id, u.nome]));
  const recarregar = () => void queryClient.invalidateQueries({ queryKey: CHAVE_DO_CALENDARIO });
  const doCalendario: Entrada[] = (consulta.data ?? []).filter((o) =>
    o.tipo === "tarefa" ? mostraTarefas : mostraEventos,
  );
  const ocorrencias: Entrada[] = [...doCalendario, ...(camadasLigadas.length > 0 ? (sistema.data ?? []) : [])];
  const marcavel = (o: Entrada) => podeMarcar(o, gerencia, concluir, conta);
  const abrirEditor = (
    novo: "evento" | "tarefa",
    existente: { item: ItemDoCalendario; ocorrencia: Ocorrencia } | null,
  ) => {
    setAviso(null);
    setPainel((antes) => ({ tipo: "editor", vez: (antes?.tipo === "editor" ? antes.vez : 0) + 1, novo, existente }));
  };

  async function marcar(o: Entrada) {
    const chave = `${o.itemId}-${o.dataOriginal}`;
    setMarcando(chave);
    setFalhaAoMarcar(null);
    setAviso(null);
    const resposta = await concluirTarefa(o.itemId, o.dataOriginal, !o.concluida);
    setMarcando(null);
    if (resposta.ok) {
      setAviso(o.concluida ? `“${o.titulo}” reaberta.` : `“${o.titulo}” concluída.`);
      recarregar();
      return;
    }

    setFalhaAoMarcar(resposta.mensagem);
  }

  /** Dragging an own item onto another day: the same PUT as an edit, with the scope for a series; the answer of the server (403, 404, stale version) is shown as is. */
  async function reagendar(o: Entrada, dia: string, escopo: Escopo) {
    setMovendo(true);
    setFalhaAoMarcar(null);
    setAviso(null);
    try {
      const item = await carregarItem(o.itemId);
      const serie = item.recorrencia != null;
      const efetivo: Escopo = serie ? escopo : "todas";
      const novoDia = efetivo === "todas" ? somarDias(item.data, diasEntre(o.dataOriginal, dia)) : dia;
      const corpo = paraCorpo({ ...formularioDo(item, novoDia) }, efetivo !== "esta", false);
      const resposta = await alterarItem(
        item.id,
        corpo,
        Number(item.versao),
        efetivo,
        serie ? o.dataOriginal : undefined,
      );
      if (resposta.ok) {
        setAviso(`“${o.titulo}” movido para ${dia.split("-").reverse().join("/")}.`);
      } else {
        setFalhaAoMarcar(resposta.mensagem);
      }
    } catch {
      setFalhaAoMarcar("Não foi possível mover. Tente de novo.");
    }

    setMovendo(false);
    setArrasto(null);
    recarregar();
  }

  function pedirMover(o: Entrada, dia: string) {
    if (o.recorrente) {
      setEscopoDoArrasto("esta");
      setArrasto({ o, dia });
      return;
    }

    void reagendar(o, dia, "todas");
  }

  const irPara = (dia: string, nova: Visao) => {
    setAncora(dia);
    setEscolhida(nova);
  };

  function conteudo() {
    if (consulta.isPending) {
      return visao === "mes" ? (
        <div className="cal-esqueleto-mes" role="status" aria-label="Carregando o calendário" aria-busy="true">
          {Array.from({ length: 35 }, (_, i) => (
            // biome-ignore lint/suspicious/noArrayIndexKey: a fixed-length list of identical placeholders, it never reorders.
            <span key={i} className="f4-skeleton" aria-hidden="true" />
          ))}
        </div>
      ) : (
        <Skeleton rows={6} label="Carregando o calendário" />
      );
    }

    if (!consulta.data) {
      return (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar o calendário.
        </Notice>
      );
    }

    const vazio = ocorrencias.length === 0;
    if (visao === "mes") {
      return (
        <>
          {vazio ? <p className="cal-vazio-mes">Nada marcado neste período.</p> : null}
          <VisaoDoMes
            janela={janela}
            ancora={ancora}
            hoje={hoje}
            ocorrencias={ocorrencias}
            onAbrir={(ocorrencia) => setPainel({ tipo: "detalhe", ocorrencia })}
            onDia={(dia) => irPara(dia, "dia")}
            arrastavel={(o) => arrastavel(o, gerencia, conta)}
            onMover={pedirMover}
          />
        </>
      );
    }

    if (vazio && visao === "lista") {
      return (
        <EmptyState title="Nada marcado neste período.">
          {gerencia
            ? "Crie um evento ou uma tarefa para ele aparecer aqui."
            : "Quando alguém marcar algo, aparece aqui."}
        </EmptyState>
      );
    }

    return (
      <VisaoDeDias
        janela={janela}
        hoje={hoje}
        ocorrencias={ocorrencias}
        todosOsDias={visao !== "lista"}
        semana={visao === "semana"}
        unidades={nomesDasUnidades}
        podeMarcar={marcavel}
        marcando={marcando}
        onAbrir={(ocorrencia) => setPainel({ tipo: "detalhe", ocorrencia })}
        onMarcar={(o) => void marcar(o)}
      />
    );
  }

  return (
    <section className="cal" aria-labelledby="cal-titulo">
      <TituloDaTela
        titleId="cal-titulo"
        title="Calendário"
        {...(celular ? {} : { subtitle: "Eventos e tarefas da unidade e da organização, com repetição." })}
        actions={
          gerencia || exportar || configuraCamadas || configuraAvisos ? (
            <>
              {configuraCamadas || configuraAvisos ? (
                <Button variant="secondary" onClick={() => setConfigurando(true)}>
                  Camadas e avisos
                </Button>
              ) : null}
              {exportar ? (
                <Button variant="secondary" onClick={() => setAssinando(true)}>
                  Assinar
                </Button>
              ) : null}
              {gerencia ? (
                <>
                  <Button variant="secondary" onClick={() => abrirEditor("tarefa", null)}>
                    Nova tarefa
                  </Button>
                  <Button onClick={() => abrirEditor("evento", null)}>Novo evento</Button>
                </>
              ) : null}
            </>
          ) : undefined
        }
      />
      {lembretes.length > 0 ? (
        <section className="cal-lembretes" aria-label="Lembretes">
          {lembretes.map((l) => (
            <Notice
              key={`${l.itemId}-${l.dataOriginal}-${l.minutos}`}
              tone="warning"
              icon="clock"
              title={`Lembrete: ${l.titulo}`}
              action={
                <Button
                  variant="secondary"
                  size="sm"
                  aria-label={`Dispensar o lembrete de ${l.titulo}`}
                  onClick={() => setLembretes((antes) => antes.filter((x) => x !== l))}
                >
                  Dispensar
                </Button>
              }
            >
              {`${l.tipo === "tarefa" ? "Tarefa" : "Evento"} ${l.diaInteiro || !l.horaInicio ? "do dia" : `às ${l.horaInicio}`} ${l.data.split("-").reverse().join("/")} (${textoDoLembrete(Number(l.minutos))}).`}
            </Notice>
          ))}
        </section>
      ) : null}
      {aviso ? <Notice tone="info">{aviso}</Notice> : null}
      {falhaAoMarcar ? <Notice tone="error">{falhaAoMarcar}</Notice> : null}
      {gerencia ? null : <Notice tone="info">Você só consulta o calendário.</Notice>}
      {sistema.isError && camadasLigadas.length > 0 ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" size="sm" onClick={() => void sistema.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar pagamentos e entregas.
        </Notice>
      ) : null}
      {camadasDaPessoa.length > 0 ? (
        <p className="cal-legenda" aria-hidden="true">
          <span>
            <span className="cal-forma" data-forma="circulo" /> Eventos e tarefas
          </span>
          {camadasDaPessoa.map((c) => (
            <span key={c.value}>
              <span className="cal-forma" data-forma={c.value === "pagamentos" ? "quadrado" : "losango"} /> {c.label}{" "}
              (do sistema)
            </span>
          ))}
        </p>
      ) : null}
      <Tabs value={visao} onValueChange={(v) => setEscolhida(v as Visao)} className="cal-tabs">
        <div className="cal-barra">
          <div className="cal-nav">
            <Button
              variant="secondary"
              iconOnly
              aria-label="Período anterior"
              onClick={() => setAncora(mover(visao, ancora, -1))}
            >
              <Icon name="back" />
            </Button>
            <Button variant="secondary" onClick={() => setAncora(hojeIso())}>
              Hoje
            </Button>
            <Button
              variant="secondary"
              iconOnly
              aria-label="Próximo período"
              onClick={() => setAncora(mover(visao, ancora, 1))}
            >
              <span className="cal-seta-adiante" aria-hidden="true">
                <Icon name="chevron" />
              </span>
            </Button>
            <h2 className="cal-periodo" aria-live="polite">
              {tituloDoPeriodo(visao, ancora)}
            </h2>
          </div>
        </div>
        <TabList aria-label="Visualização">
          {VISOES.map((v) => (
            <Tab key={v.value} value={v.value}>
              {v.label}
            </Tab>
          ))}
        </TabList>
        <div className="cal-filtros">
          <div className="cal-chips" role="group" aria-label="Mostrar">
            <Chip
              selected={mostraEventos}
              onClick={() => (mostraTarefas ? setMostraEventos(!mostraEventos) : setMostraEventos(true))}
            >
              Eventos
            </Chip>
            <Chip
              selected={mostraTarefas}
              onClick={() => (mostraEventos ? setMostraTarefas(!mostraTarefas) : setMostraTarefas(true))}
            >
              Tarefas
            </Chip>
          </div>
          {camadasDaPessoa.length > 0 ? (
            <div className="cal-chips" role="group" aria-label="Camadas do sistema">
              {camadasDaPessoa.map((c) => (
                <Chip
                  key={c.value}
                  selected={!desligadas.includes(c.value)}
                  onClick={() =>
                    setDesligadas((antes) =>
                      antes.includes(c.value) ? antes.filter((x) => x !== c.value) : [...antes, c.value],
                    )
                  }
                >
                  <span
                    className="cal-forma"
                    data-forma={c.value === "pagamentos" ? "quadrado" : "losango"}
                    aria-hidden="true"
                  />
                  {c.label}
                </Chip>
              ))}
            </div>
          ) : null}
          <Switch
            label={soUnidade ? "Só desta unidade" : "Unidade e organização"}
            checked={soUnidade}
            onCheckedChange={setSoUnidade}
          />
        </div>
        <TabPanel value={visao} className="cal-vista" aria-busy={consulta.isFetching || undefined}>
          {conteudo()}
        </TabPanel>
      </Tabs>
      {painel?.tipo === "detalhe" && painel.ocorrencia.sistema ? (
        <DetalheDoSistema entrada={painel.ocorrencia} onFechar={() => setPainel(null)} />
      ) : null}
      {painel?.tipo === "detalhe" && !painel.ocorrencia.sistema ? (
        <DetalheDaOcorrencia
          key={`${painel.ocorrencia.itemId}-${painel.ocorrencia.dataOriginal}`}
          ocorrencia={painel.ocorrencia}
          unidades={nomesDasUnidades}
          gerencia={gerencia}
          conta={conta}
          podeMarcar={marcavel(painel.ocorrencia)}
          tarefaDeOutro={painel.ocorrencia.tipo === "tarefa" && !marcavel(painel.ocorrencia)}
          financeiro={
            verFinanceiro
              ? {
                  editar: permissoes.pode("evento:editar-financeiro"),
                  verProdutos: permissoes.pode("produto:ver"),
                  // The categories of a bill are read with the right to see bills.
                  gerarConta:
                    funcionalidades.ligada("financeiro") &&
                    permissoes.pode("conta-pagar:criar") &&
                    permissoes.pode("conta-pagar:ver"),
                }
              : null
          }
          onFechar={() => setPainel(null)}
          onEditar={(item, ocorrencia) =>
            abrirEditor(item.tipo === "tarefa" ? "tarefa" : "evento", { item, ocorrencia })
          }
          onMudou={(texto) => {
            setPainel(null);
            setAviso(texto);
            recarregar();
          }}
        />
      ) : null}
      {painel?.tipo === "editor" && gerencia ? (
        <EditorDeItem
          key={painel.vez}
          existente={painel.existente}
          tipoNovo={painel.novo}
          diaInicial={visao === "dia" ? ancora : hoje}
          conta={conta}
          compartilhar={compartilhar}
          onFechar={() => setPainel(null)}
          onSalvo={(texto) => {
            setPainel(null);
            setAviso(texto);
            recarregar();
          }}
          onDesatualizado={recarregar}
        />
      ) : null}
      {configurando ? (
        <ConfiguracaoDeCamadas
          camadas={configuraCamadas}
          avisos={configuraAvisos}
          onFechar={() => setConfigurando(false)}
        />
      ) : null}
      {assinando ? <AssinaturaIcal onFechar={() => setAssinando(false)} /> : null}
      {arrasto ? (
        <BottomSheet
          open
          onOpenChange={(aberta) => {
            if (!aberta && !movendo) {
              setArrasto(null);
            }
          }}
          size="md"
          title={`Mover “${arrasto.o.titulo}”`}
          description={`Para ${arrasto.dia.split("-").reverse().join("/")}. Este item se repete.`}
          trail={["Calendário", "Mover"]}
          loading={movendo}
          footer={
            <>
              <Button variant="secondary" onClick={() => setArrasto(null)} disabled={movendo}>
                Cancelar
              </Button>
              <Button onClick={() => void reagendar(arrasto.o, arrasto.dia, escopoDoArrasto)} loading={movendo}>
                Mover
              </Button>
            </>
          }
        >
          <fieldset className="cal-escopos" disabled={movendo}>
            <legend className="f4-field-label">Esta mudança vale para</legend>
            {ESCOPOS.map((e) => (
              <Radio
                key={e.value}
                name="escopo-arrasto"
                label={e.label}
                description={e.dica}
                checked={escopoDoArrasto === e.value}
                onChange={() => setEscopoDoArrasto(e.value)}
              />
            ))}
          </fieldset>
        </BottomSheet>
      ) : null}
    </section>
  );
}
