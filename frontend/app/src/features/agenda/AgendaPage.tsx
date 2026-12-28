import { BottomSheet, Button, Notice, Select, Switch, TextField, ToneBadge, useFaixa } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Navigate } from "@tanstack/react-router";
import { type FormEvent, useId, useState } from "react";
import { AbasDeConfiguracoes, useAbasDeConfiguracoes } from "../assistente/AbasDeConfiguracoes";
import { TituloDaTela } from "../pagina/titulo";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import "./agenda.css";
import {
  type AgendaDto,
  dataBr,
  diaDaSemana,
  type ExcecaoDto,
  type Janela,
  type LinhaDaSemana,
  type LinhaDeExcecao,
  mensagemDeErro,
  montarExcecoes,
  montarSemana,
  paraExcecoes,
  paraSemana,
  textoDaJanela,
  validarExcecao,
  validarSemana,
} from "./logica";

const SEM_PERMISSAO = "Você não tem permissão para isso.";
const MAXIMO_DE_EXCECOES = 10;

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
class Recusado extends Error {}

async function carregar(): Promise<AgendaDto> {
  const { data, response } = await api.GET("/agenda");
  if (response.status === 403) {
    throw new Recusado();
  }

  if (!data) {
    throw new Error("agenda");
  }

  return data as unknown as AgendaDto;
}

interface Aviso {
  tom: "info" | "error";
  texto: string;
}

interface Resposta {
  response: Response;
  error?: { codigo: string } | undefined;
}

/** Sends one change and returns what the owner reads: a confirmation, or the message of the refusal (the server decides; this only words it). */
async function enviar(chamada: () => Promise<Resposta>, ok: string, virada: string): Promise<Aviso> {
  try {
    const { response, error } = await chamada();
    return response.ok
      ? { tom: "info", texto: ok }
      : { tom: "error", texto: mensagemDeErro(response.status, error?.codigo, virada) };
  } catch {
    return { tom: "error", texto: "Sem conexão. Tente de novo." };
  }
}

function AvisoDaSecao({ aviso }: { aviso: Aviso | null }) {
  return aviso ? <Notice tone={aviso.tom}>{aviso.texto}</Notice> : null;
}

/** A refusal of a change made in a window is said inside it, which stays open with what was typed. */
function falha(aviso: Aviso | null): string | undefined {
  return aviso?.tom === "error" ? aviso.texto : undefined;
}

function Esqueleto() {
  return (
    <section role="status" aria-label="Carregando a agenda" aria-busy="true">
      {[0, 1, 2].map((i) => (
        <div key={i} className="f4-skeleton hor-esqueleto" aria-hidden="true" />
      ))}
    </section>
  );
}

function Hoje({ dados }: { dados: AgendaDto }) {
  const queryClient = useQueryClient();
  const formulario = useId();
  const [aberto, setAberto] = useState(false);
  const [fecha, setFecha] = useState("");
  const [motivo, setMotivo] = useState("");
  const [erroDeFormato, setErroDeFormato] = useState<string | undefined>();
  const [aviso, setAviso] = useState<Aviso | null>(null);
  const [enviando, setEnviando] = useState(false);

  function abrir() {
    setAviso(null);
    setAberto(true);
  }

  async function estender(e: FormEvent) {
    e.preventDefault();
    if (!fecha) {
      setErroDeFormato("Informe o novo horário de fechamento.");
      return;
    }

    setErroDeFormato(undefined);
    setEnviando(true);
    const resultado = await enviar(
      () => api.POST("/agenda/estender-hoje", { body: { fecha, motivo: motivo.trim() || null } }),
      "Hoje estendido.",
      dados.virada,
    );
    setEnviando(false);
    setAviso(resultado);
    if (resultado.tom === "info") {
      setAberto(false);
      setFecha("");
      setMotivo("");
      await queryClient.invalidateQueries({ queryKey: ["agenda"] });
    }
  }

  return (
    <section className="hor-bloco" aria-labelledby="agenda-hoje">
      <div className="hor-cartao">
        <div className="hor-hoje">
          <div>
            <h2 id="agenda-hoje">Hoje, {dataBr(dados.diaOperacional)}</h2>
            <p>
              {dados.janelaDeHoje ? `Funciona ${textoDaJanela(dados.janelaDeHoje)}` : "Fechado hoje"}
              {dados.estendidoAte ? ` · Estendido até ${dados.estendidoAte}` : ""}
            </p>
          </div>
          <div>
            {dados.abertoAgora ? (
              <ToneBadge tone="success">Aberto agora</ToneBadge>
            ) : (
              <ToneBadge tone="alert">Fora do horário agora</ToneBadge>
            )}
            <p>
              {dados.abertoAgora
                ? "Dentro do horário, o salão lança normalmente."
                : "Fora do horário, abrir comanda e lançar rodada serão recusados pelo servidor. Fechar a conta continua liberado."}
            </p>
          </div>
          <Button variant="secondary" size="sm" onClick={abrir}>
            Estender hoje
          </Button>
        </div>
      </div>
      <AvisoDaSecao aviso={aberto ? null : aviso} />
      <BottomSheet
        open={aberto}
        onOpenChange={setAberto}
        title="Estender hoje"
        description="Só vale hoje, até a virada do dia."
        error={falha(aviso)}
        loading={enviando}
        footer={
          <>
            <Button variant="secondary" onClick={() => setAberto(false)}>
              Cancelar
            </Button>
            <Button type="submit" form={formulario} loading={enviando}>
              Estender
            </Button>
          </>
        }
      >
        <form id={formulario} onSubmit={(e) => void estender(e)} noValidate>
          <TextField
            label="Novo fechamento"
            type="time"
            value={fecha}
            onChange={(e) => setFecha(e.target.value)}
            error={erroDeFormato}
          />
          <TextField
            label="Motivo (opcional)"
            value={motivo}
            maxLength={200}
            onChange={(e) => setMotivo(e.target.value)}
            autoComplete="off"
          />
        </form>
      </BottomSheet>
    </section>
  );
}

function Semana({ dados }: { dados: AgendaDto }) {
  const queryClient = useQueryClient();
  const [linhas, setLinhas] = useState<LinhaDaSemana[]>(() => montarSemana(dados.semana));
  const [erros, setErros] = useState<Record<number, string>>({});
  const [aviso, setAviso] = useState<Aviso | null>(null);
  const [enviando, setEnviando] = useState(false);
  const hoje = diaDaSemana(dados.diaOperacional);

  const mudar = (i: number, parte: Partial<LinhaDaSemana>) =>
    setLinhas((atual) => atual.map((l, j) => (j === i ? { ...l, ...parte } : l)));

  async function salvar() {
    const achados = validarSemana(linhas);
    setErros(achados);
    if (Object.keys(achados).length > 0) {
      setAviso({ tom: "error", texto: "Corrija os horários marcados." });
      return;
    }

    setEnviando(true);
    const resultado = await enviar(
      () => api.PUT("/agenda/semana", { body: { semana: paraSemana(linhas) as Janela[], motivo: null } }),
      "Semana salva.",
      dados.virada,
    );
    setEnviando(false);
    setAviso(resultado);
    if (resultado.tom === "info") {
      await queryClient.invalidateQueries({ queryKey: ["agenda"] });
    }
  }

  return (
    <section className="hor-bloco" aria-labelledby="agenda-semana">
      <h2 id="agenda-semana" className="hor-titulo">
        Semana padrão
      </h2>
      <p className="hor-nota">
        Abertura e fechamento de cada dia. Fechar depois da meia-noite vale como o mesmo dia de trabalho, até a virada
        das {dados.virada}. Abertura e fechamento iguais significam o dia todo.
      </p>
      <div className="hor-cartao">
        <ul className="hor-lista" aria-label="Dias da semana">
          {linhas.map((l, i) => (
            <li key={l.dia} className="hor-dia" aria-current={i === hoje ? "date" : undefined}>
              <b>{l.dia}</b>
              <Switch
                label={l.aberto ? "Aberto" : "Fechado"}
                aria-label={`${l.dia}: ${l.aberto ? "aberto" : "fechado"}`}
                checked={l.aberto}
                onCheckedChange={(aberto) => mudar(i, { aberto })}
              />
              {l.aberto ? (
                <div className="hor-horas">
                  <TextField
                    label="Abre"
                    aria-label={`${l.dia}: abre`}
                    type="time"
                    value={l.abre}
                    onChange={(e) => mudar(i, { abre: e.target.value })}
                    error={erros[i]}
                  />
                  <span>às</span>
                  <TextField
                    label="Fecha"
                    aria-label={`${l.dia}: fecha`}
                    type="time"
                    value={l.fecha}
                    onChange={(e) => mudar(i, { fecha: e.target.value })}
                  />
                </div>
              ) : null}
            </li>
          ))}
        </ul>
        <div className="hor-rodape">
          <Button size="sm" onClick={() => void salvar()} loading={enviando}>
            Salvar semana
          </Button>
        </div>
      </div>
      <AvisoDaSecao aviso={aviso} />
    </section>
  );
}

const NOVA: LinhaDeExcecao = { dia: "", fechado: true, abre: "", fecha: "" };

function Excecoes({ dados }: { dados: AgendaDto }) {
  const queryClient = useQueryClient();
  const formulario = useId();
  const existentes = montarExcecoes(dados.excecoes);
  const [aberta, setAberta] = useState(false);
  const [nova, setNova] = useState<LinhaDeExcecao>(NOVA);
  const [motivo, setMotivo] = useState("");
  const [erroDeFormato, setErroDeFormato] = useState<string | null>(null);
  const [aviso, setAviso] = useState<Aviso | null>(null);
  const [enviando, setEnviando] = useState(false);
  const cheio = existentes.length >= MAXIMO_DE_EXCECOES;

  function abrir() {
    setAviso(null);
    setAberta(true);
  }

  async function gravar(lista: ExcecaoDto[], ok: string, motivoDoEnvio: string | null) {
    setEnviando(true);
    const resultado = await enviar(
      () => api.PUT("/agenda/excecoes", { body: { excecoes: lista, motivo: motivoDoEnvio } }),
      ok,
      dados.virada,
    );
    setEnviando(false);
    setAviso(resultado);
    if (resultado.tom === "info") {
      await queryClient.invalidateQueries({ queryKey: ["agenda"] });
    }

    return resultado.tom === "info";
  }

  async function adicionar(e: FormEvent) {
    e.preventDefault();
    const erro = validarExcecao(nova);
    setErroDeFormato(erro);
    if (erro) {
      return;
    }

    // A second exception on the same date replaces the first (one rule per day).
    const lista = paraExcecoes([...existentes.filter((x) => x.dia !== nova.dia), nova]);
    if (await gravar(lista, "Exceção salva.", motivo.trim() || null)) {
      setAberta(false);
      setNova(NOVA);
      setMotivo("");
    }
  }

  return (
    <section className="hor-bloco" aria-labelledby="agenda-excecoes">
      <h2 id="agenda-excecoes" className="hor-titulo">
        Exceções por data
      </h2>
      <p className="hor-nota">
        Feriados e horários especiais valem só na data e vencem a semana padrão. Datas que já passaram saem sozinhas ao
        salvar. {existentes.length} de {MAXIMO_DE_EXCECOES} exceções.
      </p>
      <div className="hor-cartao">
        {existentes.length > 0 ? (
          <ul className="hor-lista" aria-label="Exceções cadastradas">
            {existentes.map((x) => (
              <li key={x.dia} className="hor-excecao">
                <b>{dataBr(x.dia)}</b>
                <ToneBadge tone={x.fechado ? "neutral" : "warning"}>
                  {textoDaJanela(x.fechado ? null : { abre: x.abre, fecha: x.fecha })}
                </ToneBadge>
                <Button
                  variant="ghost"
                  size="sm"
                  aria-label={`Remover exceção de ${dataBr(x.dia).split(" · ")[0]}`}
                  disabled={enviando}
                  onClick={() =>
                    void gravar(paraExcecoes(existentes.filter((y) => y.dia !== x.dia)), "Exceção removida.", null)
                  }
                >
                  Remover
                </Button>
              </li>
            ))}
          </ul>
        ) : (
          <p className="hor-vazio">Nenhuma exceção cadastrada.</p>
        )}
        <div className="hor-rodape">
          <Button size="sm" disabled={cheio} onClick={abrir}>
            Nova exceção
          </Button>
          {cheio ? <p className="hor-nota">Limite atingido: remova uma exceção para incluir outra.</p> : null}
        </div>
      </div>
      <AvisoDaSecao aviso={aberta ? null : aviso} />
      <BottomSheet
        open={aberta}
        onOpenChange={setAberta}
        title="Nova exceção"
        description="Vale só para a data escolhida e vence a semana padrão."
        error={falha(aviso)}
        loading={enviando}
        footer={
          <>
            <Button variant="secondary" onClick={() => setAberta(false)}>
              Cancelar
            </Button>
            <Button type="submit" form={formulario} loading={enviando} disabled={cheio}>
              Adicionar exceção
            </Button>
          </>
        }
      >
        <form id={formulario} onSubmit={(e) => void adicionar(e)} noValidate>
          <TextField
            label="Data"
            type="date"
            value={nova.dia}
            onChange={(e) => setNova({ ...nova, dia: e.target.value })}
            error={erroDeFormato === "Escolha a data." ? erroDeFormato : undefined}
          />
          <Select
            label="O que acontece nesse dia"
            value={nova.fechado ? "fechado" : "especial"}
            onChange={(e) => setNova({ ...nova, fechado: e.target.value === "fechado" })}
          >
            <option value="fechado">Fica fechado</option>
            <option value="especial">Horário especial</option>
          </Select>
          {nova.fechado ? null : (
            <div className="hor-dupla">
              <TextField
                label="Abre às"
                type="time"
                value={nova.abre}
                onChange={(e) => setNova({ ...nova, abre: e.target.value })}
                error={erroDeFormato && erroDeFormato !== "Escolha a data." ? erroDeFormato : undefined}
              />
              <TextField
                label="Fecha às"
                type="time"
                value={nova.fecha}
                onChange={(e) => setNova({ ...nova, fecha: e.target.value })}
              />
            </div>
          )}
          <TextField
            label="Motivo (opcional)"
            value={motivo}
            maxLength={200}
            onChange={(e) => setMotivo(e.target.value)}
            autoComplete="off"
            hint="Fica no histórico da alteração."
          />
        </form>
      </BottomSheet>
    </section>
  );
}

/**
 * Agenda de funcionamento at /gestao/agenda: the weekly default, the exceptions by date and "estender hoje" of the active unit. The server decides what is allowed and when a launch is blocked
 * (409 fora-do-horario); this screen only collects the times and words the answers.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=configuracoes&ctab=agenda (section "Horário de funcionamento", cfAgendaHtml).
 */
export function AgendaPage() {
  const permissoes = usePermissoes();
  const pode = permissoes.carregado && permissoes.pode("organizacao:configurar");
  const consulta = useQuery({ queryKey: ["agenda"], queryFn: carregar, enabled: pode });
  const abas = useAbasDeConfiguracoes();
  const unidade = useContextoDaSessao()?.unidade;
  // The phone header already names the unit under the title.
  const noCelular = useFaixa() === "celular";

  if (!permissoes.carregado || (pode && consulta.isPending)) {
    return <Esqueleto />;
  }

  // Who may only set the assistant enters through the same menu entry.
  if (!pode && abas.assistente) {
    return <Navigate to="/gestao/agenda/assistente" replace />;
  }

  if (!pode || consulta.error instanceof Recusado) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  if (consulta.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void consulta.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar a agenda.
      </Notice>
    );
  }

  const dados = consulta.data;
  if (!dados) {
    return <Esqueleto />;
  }

  return (
    <section className="hor" aria-labelledby="agenda-titulo">
      <TituloDaTela
        titleId="agenda-titulo"
        title={unidade && !noCelular ? `${unidade} · Horário de funcionamento` : "Horário de funcionamento"}
        subtitle={`Fuso ${dados.fuso}. O dia de trabalho vira às ${dados.virada}.`}
      />
      <AbasDeConfiguracoes />
      <Hoje dados={dados} />
      <Semana dados={dados} />
      <Excecoes dados={dados} />
    </section>
  );
}
