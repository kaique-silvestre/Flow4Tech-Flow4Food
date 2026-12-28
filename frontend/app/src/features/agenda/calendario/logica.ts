import type { components } from "@flow4tech/api-client";
import type { IconName } from "@flow4tech/design-system";

export type Ocorrencia = components["schemas"]["OcorrenciaDto"];
export type ItemDoCalendario = components["schemas"]["ItemDoCalendarioDto"];
export type Recorrencia = components["schemas"]["RecorrenciaDto"];
export type CorpoDoItem = components["schemas"]["SalvarItemDoCalendarioRequest"];
export type ItemDoSistema = components["schemas"]["ItemDoSistemaDto"];
export type Lembrete = components["schemas"]["LembreteDto"];

/** What the views draw: an occurrence of the calendar, or a thing of the system (`sistema`), read only, carried in the same shape. */
export type Entrada = Ocorrencia & { sistema?: ItemDoSistema };

export type Camada = "pagamentos" | "entregas" | "recebiveis" | "promocoes" | "caixa" | "assinatura" | "avisos";

/** The layers of the system by the right that opens them (the server hides a layer the person may not see; this only decides whether its switch is drawn). `tipo`/`rotulo` name one of its items. */
export const CAMADAS: readonly {
  value: Camada;
  label: string;
  permissao: string;
  cor: string;
  tipo: string;
  rotulo: string;
  icone: IconName;
}[] = [
  {
    value: "pagamentos",
    label: "Pagamentos",
    permissao: "conta-pagar:ver",
    cor: "var(--f4-warning)",
    tipo: "pagamento",
    rotulo: "Pagamento",
    icone: "wallet",
  },
  {
    value: "entregas",
    label: "Entregas",
    permissao: "fornecedor:ver",
    cor: "var(--f4-info)",
    tipo: "entrega",
    rotulo: "Entrega",
    icone: "menu-compras",
  },
  {
    value: "recebiveis",
    label: "Recebíveis",
    permissao: "calendario:ver-recebiveis",
    cor: "var(--f4-success)",
    tipo: "recebivel",
    rotulo: "Recebível",
    icone: "wallet",
  },
  {
    value: "promocoes",
    label: "Promoções",
    permissao: "calendario:ver-promocoes",
    cor: "var(--f4-warning)",
    tipo: "promocao",
    rotulo: "Promoção",
    icone: "menu-promocoes",
  },
  {
    value: "caixa",
    label: "Caixa",
    permissao: "calendario:ver-caixa",
    cor: "var(--f4-info)",
    tipo: "caixa",
    rotulo: "Caixa",
    icone: "menu-caixa",
  },
  {
    value: "assinatura",
    label: "Assinatura",
    permissao: "calendario:ver-assinatura",
    cor: "var(--f4-success)",
    tipo: "assinatura",
    rotulo: "Assinatura",
    icone: "calendar",
  },
  {
    value: "avisos",
    label: "Avisos",
    permissao: "calendario:ver",
    cor: "var(--f4-info)",
    tipo: "aviso",
    rotulo: "Aviso",
    icone: "clock",
  },
];

/** Where each origin is changed: the system items are never edited in the calendar. An origin without a screen of its own (subscription, notice) has no way out. */
export const ORIGENS: Readonly<Record<string, { rota: string; acao: string }>> = {
  "conta-pagar": { rota: "/gestao/financeiro", acao: "Abrir contas a pagar" },
  "conta-receber": { rota: "/gestao/financeiro", acao: "Abrir contas a receber" },
  compra: { rota: "/gestao/compras", acao: "Abrir compras" },
  produto: { rota: "/gestao/promocoes", acao: "Abrir promoções" },
  turno: { rota: "/salao/caixa", acao: "Abrir caixa" },
};

export function entradaDoSistema(i: ItemDoSistema): Entrada {
  const camada = CAMADAS.find((c) => c.value === i.camada);
  return {
    itemId: i.origemId,
    tipo: camada?.tipo ?? i.camada,
    titulo: i.titulo,
    descricao: null,
    data: i.data,
    diaInteiro: i.horaInicio === null,
    horaInicio: i.horaInicio,
    horaFim: null,
    cor: camada?.cor ?? null,
    unidadeId: null,
    responsaveis: [],
    recorrente: false,
    // A promotion shows on every day it runs, from the same origin: the day keeps the entries apart.
    dataOriginal: i.data,
    editada: false,
    concluida: false,
    atrasada: false,
    lembreteMinutos: null,
    visibilidade: "organizacao",
    criadoPor: "",
    pedeConfirmacao: false,
    confirmacoes: [],
    sistema: i,
  };
}

const SITUACOES: Readonly<Record<string, string>> = {
  aberta: "Em aberto",
  "nao-lido": "Não lido",
  "em-dia": "Em dia",
};

/** The origin's own word, in Portuguese: "aberta" is read "Em aberto". */
export function situacaoDoSistema(i: Pick<ItemDoSistema, "situacao">): string {
  return SITUACOES[i.situacao] ?? maiuscula(i.situacao);
}

/** The mark of a system item: the icon of its layer. */
export function iconeDoTipo(o: Pick<Entrada, "tipo">): IconName {
  return CAMADAS.find((c) => c.tipo === o.tipo)?.icone ?? "calendar";
}

/** "Tarefa", "Evento" or the name of one item of a layer ("Pagamento", "Entrega", ...). */
export function rotuloDoTipo(o: Pick<Entrada, "tipo">): string {
  return o.tipo === "tarefa" ? "Tarefa" : (CAMADAS.find((c) => c.tipo === o.tipo)?.rotulo ?? "Evento");
}

/** How long before the item the reminder comes (minutes); null = none. */
export const LEMBRETES: readonly { value: string; label: string }[] = [
  { value: "", label: "Sem lembrete" },
  { value: "0", label: "Na hora" },
  { value: "15", label: "15 minutos antes" },
  { value: "30", label: "30 minutos antes" },
  { value: "60", label: "1 hora antes" },
  { value: "1440", label: "1 dia antes" },
];

export function textoDoLembrete(minutos: number): string {
  return minutos === 0
    ? "na hora"
    : (LEMBRETES.find((l) => l.value === String(minutos))?.label.toLowerCase() ?? `${minutos} minutos antes`);
}

export type Visao = "mes" | "semana" | "dia" | "lista";
export const VISOES: readonly { value: Visao; label: string }[] = [
  { value: "mes", label: "Mês" },
  { value: "semana", label: "Semana" },
  { value: "dia", label: "Dia" },
  { value: "lista", label: "Lista" },
];

/** The days are `AAAA-MM-DD` texts, the form the server speaks; a `Date` only lives inside these helpers (at noon, so a change of summer time never moves the day). */
const paraIso = (d: Date): string =>
  `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;

function deIso(iso: string): Date {
  const [a = 1970, m = 1, d = 1] = iso.split("-").map(Number);
  return new Date(a, m - 1, d, 12);
}

export const hojeIso = (): string => paraIso(new Date());

export function somarDias(iso: string, dias: number): string {
  const d = deIso(iso);
  d.setDate(d.getDate() + dias);
  return paraIso(d);
}

/** Sunday is 0, the first column (prototype `DIAS_C`). */
const diaDaSemana = (iso: string): number => deIso(iso).getDay();
const inicioDaSemana = (iso: string): string => somarDias(iso, -diaDaSemana(iso));
const primeiroDoMes = (iso: string): string => `${iso.slice(0, 7)}-01`;
const diasDoMesDe = (iso: string): number => {
  const d = deIso(primeiroDoMes(iso));
  return new Date(d.getFullYear(), d.getMonth() + 1, 0).getDate();
};

export interface Janela {
  de: string;
  ate: string;
}

/** The days the view draws (both ends included): the month grid starts on the Sunday of its first week. */
export function janelaDaVisao(visao: Visao, ancora: string): Janela {
  switch (visao) {
    case "mes": {
      const de = inicioDaSemana(primeiroDoMes(ancora));
      const linhas = Math.ceil((diaDaSemana(primeiroDoMes(ancora)) + diasDoMesDe(ancora)) / 7);
      return { de, ate: somarDias(de, linhas * 7 - 1) };
    }
    case "semana": {
      const de = inicioDaSemana(ancora);
      return { de, ate: somarDias(de, 6) };
    }
    case "dia":
      return { de: ancora, ate: ancora };
    case "lista":
      // The last week too: a task left open on one of those days is still late, and the list is where it is looked for.
      return { de: somarDias(ancora, -7), ate: somarDias(ancora, 29) };
  }
}

/** One step back or forward: a month, a week, a day or 30 days of the list. */
export function mover(visao: Visao, ancora: string, sentido: -1 | 1): string {
  switch (visao) {
    case "mes": {
      const d = deIso(primeiroDoMes(ancora));
      return paraIso(new Date(d.getFullYear(), d.getMonth() + sentido, 1, 12));
    }
    case "semana":
      return somarDias(ancora, 7 * sentido);
    case "dia":
      return somarDias(ancora, sentido);
    case "lista":
      return somarDias(ancora, 30 * sentido);
  }
}

export function diasDaJanela({ de, ate }: Janela): string[] {
  const dias: string[] = [];
  for (let d = de; d <= ate; d = somarDias(d, 1)) {
    dias.push(d);
  }

  return dias;
}

const maiuscula = (t: string) => t.charAt(0).toUpperCase() + t.slice(1);
const formato = (iso: string, opcoes: Intl.DateTimeFormatOptions) =>
  new Intl.DateTimeFormat("pt-BR", opcoes).format(deIso(iso));

export function tituloDoPeriodo(visao: Visao, ancora: string): string {
  const { de, ate } = janelaDaVisao(visao, ancora);
  switch (visao) {
    case "mes":
      return maiuscula(formato(ancora, { month: "long", year: "numeric" }));
    case "dia":
      return maiuscula(formato(ancora, { weekday: "long", day: "numeric", month: "long", year: "numeric" }));
    default:
      return de.slice(0, 7) === ate.slice(0, 7)
        ? `${formato(de, { day: "numeric" })} a ${formato(ate, { day: "numeric", month: "long", year: "numeric" })}`
        : `${formato(de, { day: "numeric", month: "short" })} a ${formato(ate, { day: "numeric", month: "short", year: "numeric" })}`;
  }
}

/** "sexta-feira, 27 de novembro". */
export const diaPorExtenso = (iso: string): string =>
  maiuscula(formato(iso, { weekday: "long", day: "numeric", month: "long" }));

const dataBr = (iso: string): string => formato(iso, { day: "2-digit", month: "2-digit", year: "numeric" });

export const DIAS_DA_SEMANA = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"] as const;

/** All day first, then by start hour, then by title. */
function ordenar(a: Entrada, b: Entrada): number {
  return (
    Number(b.diaInteiro) - Number(a.diaInteiro) ||
    (a.horaInicio ?? "").localeCompare(b.horaInicio ?? "") ||
    a.titulo.localeCompare(b.titulo, "pt-BR")
  );
}

export function porDia(ocorrencias: readonly Entrada[]): Map<string, Entrada[]> {
  const dias = new Map<string, Entrada[]>();
  for (const o of [...ocorrencias].sort(ordenar)) {
    dias.set(o.data, [...(dias.get(o.data) ?? []), o]);
  }

  return dias;
}

export const ehTarefa = (o: Pick<Ocorrencia, "tipo">): boolean => o.tipo === "tarefa";

export function horario(o: Pick<Ocorrencia, "diaInteiro" | "horaInicio" | "horaFim">): string {
  if (o.diaInteiro || !o.horaInicio) {
    return "Dia inteiro";
  }

  return o.horaFim ? `${o.horaInicio} às ${o.horaFim}` : o.horaInicio;
}

export type Situacao = "concluida" | "atrasada" | "pendente";

/** Only a task has a situation: an open one whose day has passed is late (the server decides, this words it). */
export function situacao(o: Entrada): Situacao | null {
  if (!ehTarefa(o)) {
    return null;
  }

  return o.concluida ? "concluida" : o.atrasada ? "atrasada" : "pendente";
}

export const NOME_DA_SITUACAO: Record<Situacao, string> = {
  concluida: "Concluída",
  atrasada: "Atrasada",
  pendente: "Pendente",
};

/** Whether the person may tick the task: who manages the calendar, or a responsible one; the server repeats the check. */
export function podeMarcar(o: Ocorrencia, gerencia: boolean, concluir: boolean, conta: string | null): boolean {
  return ehTarefa(o) && concluir && (gerencia || (conta !== null && o.responsaveis.includes(conta)));
}

export const FREQUENCIAS = [
  ["diaria", "Todo dia", "dia(s)"],
  ["semanal", "Toda semana", "semana(s)"],
  ["mensal", "Todo mês", "mês(es)"],
  ["anual", "Todo ano", "ano(s)"],
] as const;

export function textoDaRecorrencia(r: Recorrencia): string {
  const intervalo = Number(r.intervalo);
  const base = FREQUENCIAS.find(([f]) => f === r.frequencia);
  const quando = intervalo > 1 && base ? `A cada ${intervalo} ${base[2]}` : (base?.[1] ?? "Repete");
  if (r.terminaEm) {
    return `${quando}, até ${dataBr(r.terminaEm)}`;
  }

  return r.ocorrencias ? `${quando}, ${Number(r.ocorrencias)} vezes` : quando;
}

/** The colors an item may carry, by name: the server keeps `#RRGGBB`. Never the only sign: the name is in the form and the kind is written in every row. */
export const CORES = [
  { valor: "#2563eb", nome: "Azul" },
  { valor: "#16a34a", nome: "Verde" },
  { valor: "#d97706", nome: "Âmbar" },
  { valor: "#e11d48", nome: "Rosa" },
  { valor: "#64748b", nome: "Cinza" },
] as const;

export type Escopo = "todas" | "esta" | "esta-e-seguintes";

export const ESCOPOS: readonly { value: Escopo; label: string; dica: string }[] = [
  { value: "esta", label: "Só esta ocorrência", dica: "As outras continuam como estão." },
  { value: "esta-e-seguintes", label: "Esta e as seguintes", dica: "As anteriores ficam como estão." },
  { value: "todas", label: "Todas as ocorrências", dica: "A série inteira." },
];

export type Visibilidade = "pessoal" | "unidade" | "organizacao";

export const VISIBILIDADES: readonly { value: Visibilidade; label: string; compartilha: boolean }[] = [
  { value: "pessoal", label: "Só eu e quem for responsável", compartilha: false },
  { value: "unidade", label: "Toda a unidade", compartilha: true },
  { value: "organizacao", label: "Toda a organização", compartilha: true },
];

const visibilidadeConhecida = (v: string): Visibilidade => (v === "pessoal" || v === "organizacao" ? v : "unidade");

export const NOME_DA_RESPOSTA: Record<string, string> = {
  aceito: "Aceitou",
  recusado: "Recusou",
  "sem-resposta": "Sem resposta",
};

/** Only the person who created an item moves it by dragging; things of the system never move. */
export const arrastavel = (o: Entrada, gerencia: boolean, conta: string | null): boolean =>
  gerencia && !o.sistema && conta !== null && o.criadoPor === conta;

/** Whole days from `de` to `para` (both `YYYY-MM-DD`). */
export function diasEntre(de: string, para: string): number {
  const t = (iso: string) => Date.UTC(Number(iso.slice(0, 4)), Number(iso.slice(5, 7)) - 1, Number(iso.slice(8, 10)));
  return Math.round((t(para) - t(de)) / 86_400_000);
}

export interface Formulario {
  tipo: "evento" | "tarefa";
  titulo: string;
  descricao: string;
  data: string;
  diaInteiro: boolean;
  horaInicio: string;
  horaFim: string;
  cor: string;
  daOrganizacao: boolean;
  visibilidade: Visibilidade;
  pedeConfirmacao: boolean;
  frequencia: "" | "diaria" | "semanal" | "mensal" | "anual";
  intervalo: string;
  termino: "nunca" | "data" | "vezes";
  terminaEm: string;
  vezes: string;
  responsaveis: readonly string[];
  lembrete: string;
}

export function formularioNovo(
  tipo: Formulario["tipo"],
  data: string,
  conta: string | null,
  visibilidade: Visibilidade = "unidade",
): Formulario {
  return {
    tipo,
    titulo: "",
    descricao: "",
    data,
    diaInteiro: false,
    horaInicio: "09:00",
    horaFim: "10:00",
    cor: CORES[0].valor,
    daOrganizacao: visibilidade === "organizacao",
    visibilidade,
    pedeConfirmacao: false,
    frequencia: "",
    intervalo: "1",
    termino: "nunca",
    terminaEm: "",
    vezes: "",
    responsaveis: tipo === "tarefa" && conta ? [conta] : [],
    lembrete: "",
  };
}

const frequenciaConhecida = (f: string): Formulario["frequencia"] =>
  f === "diaria" || f === "semanal" || f === "mensal" || f === "anual" ? f : "";

/** The form of an existing item; `data` is where the date field starts (the series start, or the day of the occurrence being edited alone). */
export function formularioDo(item: ItemDoCalendario, data: string = item.data): Formulario {
  const r = item.recorrencia;
  return {
    tipo: item.tipo === "tarefa" ? "tarefa" : "evento",
    titulo: item.titulo,
    descricao: item.descricao ?? "",
    data,
    diaInteiro: item.diaInteiro,
    horaInicio: item.horaInicio ?? "09:00",
    horaFim: item.horaFim ?? "10:00",
    cor: item.cor ?? CORES[0].valor,
    daOrganizacao: item.daOrganizacao,
    visibilidade: visibilidadeConhecida(item.visibilidade),
    pedeConfirmacao: item.pedeConfirmacao,
    frequencia: r ? frequenciaConhecida(r.frequencia) : "",
    intervalo: r ? String(Number(r.intervalo)) : "1",
    termino: r?.terminaEm ? "data" : r?.ocorrencias ? "vezes" : "nunca",
    terminaEm: r?.terminaEm ?? "",
    vezes: r?.ocorrencias ? String(Number(r.ocorrencias)) : "",
    responsaveis: item.responsaveis,
    lembrete:
      item.lembreteMinutos === null || item.lembreteMinutos === undefined ? "" : String(Number(item.lembreteMinutos)),
  };
}

export type Erros = Partial<
  Record<"titulo" | "data" | "horaInicio" | "horaFim" | "intervalo" | "terminaEm" | "vezes", string>
>;

const HORA = /^([01]\d|2[0-3]):[0-5]\d$/;
const DATA = /^\d{4}-\d{2}-\d{2}$/;

/** Format and the obvious order only; what a series may be is the server's answer, shown as its message. `serie` false hides the repeat fields (editing one occurrence alone). */
/** Only an event may cross midnight; a start equal to the end says nothing. */
export const terminaNoDiaSeguinte = (f: Pick<Formulario, "tipo" | "horaInicio" | "horaFim">): boolean =>
  f.tipo === "evento" && HORA.test(f.horaInicio) && HORA.test(f.horaFim) && f.horaFim < f.horaInicio;

export function validar(f: Formulario, serie = true): Erros {
  const erros: Erros = {};
  if (f.titulo.trim() === "") {
    erros.titulo = "Dê um título.";
  }

  if (!DATA.test(f.data)) {
    erros.data = "Escolha o dia.";
  }

  if (!f.diaInteiro) {
    if (!HORA.test(f.horaInicio)) {
      erros.horaInicio = "Informe a hora de início.";
    }

    if (f.horaFim !== "" && !HORA.test(f.horaFim)) {
      erros.horaFim = "Use o formato HH:mm.";
    } else if (HORA.test(f.horaInicio) && HORA.test(f.horaFim) && f.horaFim <= f.horaInicio) {
      if (!terminaNoDiaSeguinte(f)) {
        erros.horaFim = "O fim vem depois do início.";
      }
    }
  }

  if (serie && f.frequencia !== "") {
    const n = Number(f.intervalo);
    if (!Number.isInteger(n) || n < 1 || n > 99) {
      erros.intervalo = "Use de 1 a 99.";
    }

    if (f.termino === "data" && (!DATA.test(f.terminaEm) || f.terminaEm < f.data)) {
      erros.terminaEm = "Escolha um dia depois do começo.";
    }

    if (f.termino === "vezes") {
      const v = Number(f.vezes);
      if (!Number.isInteger(v) || v < 1 || v > 999) {
        erros.vezes = "Use de 1 a 999.";
      }
    }
  }

  return erros;
}

/** `daOrganizacao` goes only when the person may have changed it: omitted, the server keeps the item where it is (an edit never moves it by accident). */
export function paraCorpo(f: Formulario, serie = true, enviarOnde = true): CorpoDoItem {
  const recorrencia =
    serie && f.frequencia !== ""
      ? {
          frequencia: f.frequencia,
          intervalo: Number(f.intervalo),
          ...(f.termino === "data" ? { terminaEm: f.terminaEm } : {}),
          ...(f.termino === "vezes" ? { ocorrencias: Number(f.vezes) } : {}),
        }
      : null;
  return {
    tipo: f.tipo,
    titulo: f.titulo.trim(),
    descricao: f.descricao.trim() === "" ? null : f.descricao.trim(),
    data: f.data,
    diaInteiro: f.diaInteiro,
    horaInicio: f.diaInteiro ? null : f.horaInicio,
    horaFim: f.diaInteiro || f.horaFim === "" ? null : f.horaFim,
    cor: f.cor,
    ...(enviarOnde ? { daOrganizacao: f.daOrganizacao, visibilidade: f.visibilidade } : {}),
    pedeConfirmacao: f.pedeConfirmacao && f.responsaveis.length > 0,
    recorrencia,
    responsaveis: [...f.responsaveis],
    lembreteMinutos: f.lembrete === "" ? null : Number(f.lembrete),
  };
}

/** What the person reads for a refused call; a bare 403 never says why (the server decides who may). */
export function mensagemDeErro(status: number, codigo: string | undefined): string {
  if (status === 403) {
    return "Você não tem permissão para isso.";
  }

  if (codigo === "versao-desatualizada") {
    return "Este item foi alterado por outra pessoa. Feche e abra de novo para ver a versão atual.";
  }

  if (codigo === "nao-encontrado") {
    return "Este item não existe mais.";
  }

  if (codigo === "invalido" || codigo === "janela-invalida") {
    return "Confira os campos: o servidor não aceitou estes dados.";
  }

  return "Não foi possível concluir. Tente de novo.";
}
