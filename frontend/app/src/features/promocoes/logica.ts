import type { components } from "@flow4tech/api-client";
import { formatBRL } from "@flow4tech/design-system";

type RegraDto = components["schemas"]["PromocaoRegraDto"];

export type Tipo = "percentual" | "valor" | "combo";

/** A promotion or combo as the screen reads it. `dias`: 0 Sunday to 6 Saturday; `horaInicio`/`horaFim`: "HH:mm" on the unit's wall clock. */
export interface Regra {
  id: string;
  nome: string;
  tipo: Tipo;
  percentual: number | null;
  /** Off each unit (`valor`) or the price of one full set (`combo`). */
  valorCentavos: number | null;
  todasAsUnidades: boolean;
  ativo: boolean;
  /** ISO instants; the rule holds in [validoDe, validoAte). */
  validoDe: string | null;
  validoAte: string | null;
  dias: number[];
  horaInicio: string | null;
  horaFim: string | null;
  versao: number;
  produtos: { produtoId: string; quantidade: number }[];
}

export type Situacao = "agora" | "agendada" | "fora" | "desativada" | "encerrada";

export interface ProdutoDoCardapio {
  id: string;
  nome: string;
  precoCentavos: number;
}

const numeroOuNulo = (valor: number | string | null) => (valor === null ? null : Number(valor));

/** The generated client types numbers as number-or-string; the screen works with numbers. */
export function paraRegra(dto: RegraDto): Regra {
  return {
    id: dto.id,
    nome: dto.nome,
    tipo: dto.tipo as Tipo,
    percentual: numeroOuNulo(dto.percentual),
    valorCentavos: numeroOuNulo(dto.valorCentavos),
    todasAsUnidades: dto.todasAsUnidades,
    ativo: dto.ativo,
    validoDe: dto.validoDe,
    validoAte: dto.validoAte,
    dias: dto.diasDaSemana.map(Number),
    horaInicio: dto.horaInicio,
    horaFim: dto.horaFim,
    versao: Number(dto.versao),
    produtos: dto.produtos.map((p) => ({ produtoId: p.produtoId, quantidade: Number(p.quantidade) })),
  };
}

export type FiltroDeTipo = "todas" | "promocoes" | "combos";
export type FiltroDeSituacao = "qualquer" | "agora" | "agendada" | "fora" | "paradas";

export function doTipo(r: Regra, filtro: FiltroDeTipo): boolean {
  return filtro === "todas" || (filtro === "combos") === (r.tipo === "combo");
}

/** `paradas`: turned off or past its last day, neither one holds again by itself. */
export function naSituacao(r: Regra, filtro: FiltroDeSituacao, agora: Date): boolean {
  if (filtro === "qualquer") {
    return true;
  }

  const atual = situacao(r, agora);
  return filtro === "paradas" ? atual === "desativada" || atual === "encerrada" : atual === filtro;
}

const doisDigitos = (n: number) => String(n).padStart(2, "0");
const hora = (d: Date) => `${doisDigitos(d.getHours())}:${doisDigitos(d.getMinutes())}`;
/** The date of an instant on the device's calendar, as a date input holds it ("aaaa-mm-dd"). */
const dataLocal = (d: Date) => `${d.getFullYear()}-${doisDigitos(d.getMonth() + 1)}-${doisDigitos(d.getDate())}`;
const dataBr = (data: string) => data.split("-").reverse().join("/");

/** The window ends before it starts: it runs into the next day. */
export function atravessaMeiaNoite(inicio: string | null, fim: string | null): boolean {
  return inicio !== null && fim !== null && inicio !== "" && fim !== "" && fim <= inicio;
}

/** The first and the last day a rule holds ("" when open on that side). A window past midnight belongs to the day it started, so its end instant falls on the day after the last one. */
function periodoEmDias(r: Regra): { primeiro: string; ultimo: string } {
  let ultimo = "";
  if (r.validoAte !== null) {
    const fim = new Date(r.validoAte);
    if (atravessaMeiaNoite(r.horaInicio, r.horaFim) && hora(fim) === r.horaFim) {
      fim.setDate(fim.getDate() - 1);
    } else {
      fim.setMilliseconds(fim.getMilliseconds() - 1);
    }

    ultimo = dataLocal(fim);
  }

  return { primeiro: r.validoDe === null ? "" : dataLocal(new Date(r.validoDe)), ultimo };
}

/** One-off ("Pontual") is a closed period with every day in it; anything else repeats. The server stores no such word. */
function pontual(r: Regra): boolean {
  return r.validoDe !== null && r.validoAte !== null && r.dias.length === 7;
}

const NOMES = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"] as const;
/** Monday first, as the week is read here. */
const desdeSegunda = (a: number, b: number) => ((a + 6) % 7) - ((b + 6) % 7);

/** The days as the editor offers them: number (0 Sunday) and button text. */
export const DIAS_DA_SEMANA = [1, 2, 3, 4, 5, 6, 0].map((dia) => {
  const nome = NOMES[dia] ?? "";
  return { dia, nome: nome.charAt(0).toUpperCase() + nome.slice(1) };
});

function textoDosDias(lista: readonly number[]): string {
  if (lista.length === 7) {
    return "todos os dias";
  }

  const ordem = [...lista].sort(desdeSegunda);
  if (ordem.join() === "1,2,3,4,5") {
    return "seg a sex";
  }

  const nomes = ordem.map((d) => NOMES[d] ?? "");
  return nomes.length > 1 ? `${nomes.slice(0, -1).join(", ")} e ${nomes.at(-1)}` : (nomes[0] ?? "");
}

export function textoDeQuando(r: Regra): string {
  const { primeiro, ultimo } = periodoEmDias(r);
  const horas =
    r.horaInicio === null
      ? "o dia todo"
      : `das ${r.horaInicio} às ${r.horaFim}${atravessaMeiaNoite(r.horaInicio, r.horaFim) ? " do dia seguinte" : ""}`;
  if (pontual(r)) {
    const periodo = primeiro === ultimo ? dataBr(primeiro) : `${dataBr(primeiro)} a ${dataBr(ultimo)}`;
    return ["Pontual", periodo, horas].join(" · ");
  }

  return [
    "Recorrente",
    textoDosDias(r.dias),
    horas,
    ...(primeiro ? [`desde ${dataBr(primeiro)}`] : []),
    ultimo ? `até ${dataBr(ultimo)}` : "sem data final",
  ].join(" · ");
}

export const textoDoPercentual = (percentual: number) => `${String(percentual).replace(".", ",")}%`;

/** The table price of one full set, or null when a product is not in the menu we have. */
export function precoDeTabela(produtos: Regra["produtos"], cardapio: readonly ProdutoDoCardapio[]): number | null {
  let total = 0;
  for (const p of produtos) {
    const achado = cardapio.find((c) => c.id === p.produtoId);
    if (!achado) {
      return null;
    }

    total += achado.precoCentavos * p.quantidade;
  }

  return total;
}

export function textoDaOferta(
  r: Regra,
  cardapio: readonly ProdutoDoCardapio[] | undefined,
): { valor: string; nota: string } {
  if (r.tipo === "percentual") {
    return { valor: textoDoPercentual(r.percentual ?? 0), nota: "de desconto" };
  }

  const valor = formatBRL(r.valorCentavos ?? 0);
  if (r.tipo === "valor") {
    return { valor, nota: "de desconto por unidade" };
  }

  const tabela = precoDeTabela(r.produtos, cardapio ?? []);
  const economia = tabela === null ? 0 : tabela - (r.valorCentavos ?? 0);
  return { valor, nota: economia > 0 ? `economiza ${formatBRL(economia)}` : "preço fechado" };
}

const contagem = (n: number, um: string, varios: string) => `${n} ${n === 1 ? um : varios}`;

export function textoDosProdutos(r: Regra, cardapio: readonly ProdutoDoCardapio[] | undefined): string {
  const combo = r.tipo === "combo";
  if (cardapio === undefined) {
    return combo
      ? contagem(
          r.produtos.reduce((soma, p) => soma + p.quantidade, 0),
          "item no combo",
          "itens no combo",
        )
      : contagem(r.produtos.length, "produto", "produtos");
  }

  const nome = (id: string) => cardapio.find((c) => c.id === id)?.nome ?? "produto fora do cardápio";
  if (combo) {
    return r.produtos.map((p) => `${p.quantidade > 1 ? `${p.quantidade}× ` : ""}${nome(p.produtoId)}`).join(" + ");
  }

  const primeiros = r.produtos
    .slice(0, 3)
    .map((p) => nome(p.produtoId))
    .join(", ");
  return `${contagem(r.produtos.length, "produto", "produtos")}: ${primeiros}${r.produtos.length > 3 ? "…" : ""}`;
}

const SEMANA = 7 * 1440;
/** A stretch [start, end) in minutes of a week that starts Sunday 00:00. */
type Trecho = [number, number];

const minutos = (hhmm: string) => Number(hhmm.slice(0, 2)) * 60 + Number(hhmm.slice(3, 5));

/** Cut at the end of the week: Saturday night runs into Sunday. */
function trechos(inicio: number, duracao: number): Trecho[] {
  const fim = inicio + duracao;
  return fim <= SEMANA
    ? [[inicio, fim]]
    : [
        [inicio, SEMANA],
        [0, fim - SEMANA],
      ];
}

function naSemana(r: Regra): Trecho[] {
  const inicio = r.horaInicio === null ? 0 : minutos(r.horaInicio);
  const duracao = r.horaInicio === null || r.horaFim === null ? 1440 : (minutos(r.horaFim) - inicio + 1440) % 1440;
  return r.dias.flatMap((dia) => trechos(dia * 1440 + inicio, duracao));
}

function cruzar(a: readonly Trecho[], b: readonly Trecho[]): Trecho[] {
  return a.flatMap(([a1, a2]) =>
    b.flatMap(([b1, b2]): Trecho[] => {
      const inicio = Math.max(a1, b1);
      const fim = Math.min(a2, b2);
      return inicio < fim ? [[inicio, fim]] : [];
    }),
  );
}

const desde = (r: Regra) => (r.validoDe === null ? Number.NEGATIVE_INFINITY : Date.parse(r.validoDe));
const ate = (r: Regra) => (r.validoAte === null ? Number.POSITIVE_INFINITY : Date.parse(r.validoAte));

/** Is there a moment from now on when both rules hold? The periods must meet, and so must days and hours; a period shorter than a week only has the weekdays it really covers. */
function encontram(a: Regra, b: Regra, agora: Date): boolean {
  const inicio = Math.max(agora.getTime(), desde(a), desde(b));
  const fim = Math.min(ate(a), ate(b));
  if (inicio >= fim) {
    return false;
  }

  const comum = cruzar(naSemana(a), naSemana(b));
  const duracao = (fim - inicio) / 60_000;
  if (duracao >= SEMANA) {
    return comum.length > 0;
  }

  const d = new Date(inicio);
  return cruzar(comum, trechos(d.getDay() * 1440 + d.getHours() * 60 + d.getMinutes(), duracao)).length > 0;
}

/**
 * The other rules that dispute a product with this one at some moment. The server does not refuse overlapping rules (ADR-020: each line takes one promotion, combos first, then the best discount), so this is a
 * warning for who manages them. Turned off or ended rules dispute nothing.
 */
export function conflitos(alvo: Regra, outras: readonly Regra[], agora: Date): Regra[] {
  const vale = (r: Regra) => r.ativo && ate(r) > agora.getTime();
  if (!vale(alvo)) {
    return [];
  }

  const produtos = new Set(alvo.produtos.map((p) => p.produtoId));
  return outras.filter(
    (o) =>
      o.id !== alvo.id && vale(o) && o.produtos.some((p) => produtos.has(p.produtoId)) && encontram(alvo, o, agora),
  );
}

export const nomesEntreAspas = (regras: readonly Regra[]) => regras.map((r) => `“${r.nome}”`).join(", ");

/** What the editor holds, as typed. `centavos` is the money field's digits (the amount off per unit, or the price of the combo). */
export interface Formulario {
  nome: string;
  tipo: Tipo;
  percentual: string;
  centavos: string;
  /** Units per chosen product (1 for a discount, the quantity of a full set for a combo); absent or 0 = not chosen. */
  quantidades: Record<string, number>;
  quando: "pontual" | "recorrente";
  /** "aaaa-mm-dd" or "". */
  primeiro: string;
  ultimo: string;
  dias: number[];
  comHorario: boolean;
  horaInicio: string;
  horaFim: string;
  todasAsUnidades: boolean;
  ativo: boolean;
}

const TODOS_OS_DIAS = [0, 1, 2, 3, 4, 5, 6];
const MAXIMO_DE_PRODUTOS = 20;

export function formularioNovo(tipo: Tipo): Formulario {
  return {
    nome: "",
    tipo,
    percentual: "",
    centavos: "",
    quantidades: {},
    quando: "recorrente",
    primeiro: "",
    ultimo: "",
    dias: [1, 2, 3, 4, 5],
    comHorario: false,
    horaInicio: "",
    horaFim: "",
    todasAsUnidades: true,
    ativo: true,
  };
}

export function formularioDaRegra(r: Regra): Formulario {
  const periodo = periodoEmDias(r);
  const umaVez = pontual(r);
  return {
    nome: r.nome,
    tipo: r.tipo,
    percentual: r.percentual === null ? "" : String(r.percentual).replace(".", ","),
    centavos: r.valorCentavos === null ? "" : String(r.valorCentavos),
    quantidades: Object.fromEntries(r.produtos.map((p) => [p.produtoId, p.quantidade])),
    quando: umaVez ? "pontual" : "recorrente",
    primeiro: periodo.primeiro,
    ultimo: umaVez && periodo.ultimo === periodo.primeiro ? "" : periodo.ultimo,
    dias: [...r.dias],
    comHorario: r.horaInicio !== null,
    horaInicio: r.horaInicio ?? "",
    horaFim: r.horaFim ?? "",
    todasAsUnidades: r.todasAsUnidades,
    ativo: r.ativo,
  };
}

/** The instant of a date and time on the device's clock, `maisDias` days later. */
function instante(data: string, hhmm: string, maisDias = 0): string {
  const [ano, mes, dia] = data.split("-").map(Number) as [number, number, number];
  return new Date(ano, mes - 1, dia + maisDias, Math.trunc(minutos(hhmm) / 60), minutos(hhmm) % 60).toISOString();
}

/** From the first day (at the start of a window past midnight) to the end of the last one (the next midnight, or the end of the window that started on it). */
function instantes(f: Formulario): { validoDe: string | null; validoAte: string | null } {
  const viraANoite = f.comHorario && atravessaMeiaNoite(f.horaInicio, f.horaFim);
  const ultimo = f.quando === "pontual" ? f.ultimo || f.primeiro : f.ultimo;
  return {
    validoDe: f.primeiro ? instante(f.primeiro, viraANoite ? f.horaInicio : "00:00") : null,
    validoAte: ultimo ? instante(ultimo, viraANoite ? f.horaFim : "00:00", 1) : null,
  };
}

/** "12,5" -> 12.5; null unless above 0, up to 100 and with at most two decimals (the server's rule). */
export function lerPercentual(texto: string): number | null {
  const limpo = texto.trim();
  if (!/^\d{1,3}([.,]\d{1,2})?$/.test(limpo)) {
    return null;
  }

  const n = Number(limpo.replace(",", "."));
  return n > 0 && n <= 100 ? n : null;
}

/** The products the form has marked, as the creation route takes them. */
export const escolhidos = (f: Formulario) =>
  Object.entries(f.quantidades)
    .filter(([, quantidade]) => quantidade > 0)
    .map(([produtoId, quantidade]) => ({ produtoId, quantidade: f.tipo === "combo" ? quantidade : 1 }));

function campos(f: Formulario) {
  return {
    nome: f.nome.trim(),
    percentual: f.tipo === "percentual" ? lerPercentual(f.percentual) : null,
    valorCentavos: f.tipo === "percentual" ? null : Number(f.centavos),
    todasAsUnidades: f.todasAsUnidades,
    ativo: f.ativo,
    ...instantes(f),
    diasDaSemana: f.quando === "pontual" ? TODOS_OS_DIAS : [...f.dias].sort((a, b) => a - b),
    horaInicio: f.comHorario ? f.horaInicio : null,
    horaFim: f.comHorario ? f.horaFim : null,
  };
}

export function corpoDeCriacao(f: Formulario): components["schemas"]["CriarPromocaoRequest"] {
  return { ...campos(f), tipo: f.tipo, produtos: escolhidos(f) };
}

/** The rule the form describes right now (to preview it and to find conflicts before saving), or null while its dates, days or hours do not make one. */
export function regraDoFormulario(f: Formulario, base: Regra | null): Regra | null {
  const erros = validar(f, false);
  if (erros.primeiro || erros.ultimo || erros.dias || erros.horario) {
    return null;
  }

  const { diasDaSemana, ...resto } = campos(f);
  return {
    ...resto,
    id: base?.id ?? "",
    tipo: f.tipo,
    dias: diasDaSemana,
    versao: base?.versao ?? 0,
    produtos: base?.produtos ?? escolhidos(f),
  };
}

/** The whole rule as the update route wants it, with the version the form was opened on. Stored instants are kept as they are unless the edit changes them. */
export function corpoDeAlteracao(f: Formulario, base: Regra): components["schemas"]["AlterarPromocaoRequest"] {
  const novos = campos(f);
  const antes = instantes(formularioDaRegra(base));
  return {
    ...novos,
    versao: base.versao,
    validoDe: novos.validoDe === antes.validoDe ? base.validoDe : novos.validoDe,
    validoAte: novos.validoAte === antes.validoAte ? base.validoAte : novos.validoAte,
  };
}

/** On or off in one tap: the rule exactly as stored, only the switch changed. */
export function corpoDeAtivacao(r: Regra, ativo: boolean): components["schemas"]["AlterarPromocaoRequest"] {
  return {
    versao: r.versao,
    nome: r.nome,
    percentual: r.percentual,
    valorCentavos: r.valorCentavos,
    todasAsUnidades: r.todasAsUnidades,
    ativo,
    validoDe: r.validoDe,
    validoAte: r.validoAte,
    diasDaSemana: r.dias,
    horaInicio: r.horaInicio,
    horaFim: r.horaFim,
  };
}

export type Erros = Partial<
  Record<"nome" | "desconto" | "produtos" | "primeiro" | "ultimo" | "dias" | "horario", string>
>;

function erroDoDesconto(f: Formulario): string | undefined {
  if (f.tipo === "percentual") {
    return lerPercentual(f.percentual) === null
      ? "Informe um percentual acima de 0 e até 100, com até 2 casas."
      : undefined;
  }

  if (Number(f.centavos) >= 1) {
    return undefined;
  }

  return f.tipo === "combo" ? "Informe o preço do combo." : "Informe o desconto por unidade.";
}

function erroDosProdutos(f: Formulario): string | undefined {
  const lista = escolhidos(f);
  if (lista.length === 0) {
    return "Escolha ao menos um produto.";
  }

  if (lista.length > MAXIMO_DE_PRODUTOS) {
    return `São até ${MAXIMO_DE_PRODUTOS} produtos por regra.`;
  }

  return f.tipo === "combo" && lista.reduce((soma, p) => soma + p.quantidade, 0) < 2
    ? "O combo precisa de 2 unidades ou mais."
    : undefined;
}

/** What one unit costs with the discount being typed, or null while there is none to show (a combo has a price for the whole set only). Whole cents, a percent rounded half up like the server (ADR-018). */
export function precoComDesconto(f: Formulario, precoCentavos: number): number | null {
  if (f.tipo === "percentual") {
    const percentual = lerPercentual(f.percentual);
    return percentual === null
      ? null
      : precoCentavos - Math.round((precoCentavos * Math.round(percentual * 100)) / 10_000);
  }

  const abate = f.tipo === "valor" ? Number(f.centavos) : 0;
  return abate > 0 ? Math.max(0, precoCentavos - abate) : null;
}

/** A recurring rule told to end on a date needs the date: left blank it would never end. (A one-off one with no second date holds its single day.) */
function erroDaUltima(f: Formulario, terminaEmData: boolean): string | undefined {
  if (terminaEmData && f.quando === "recorrente" && !f.ultimo) {
    return "Informe a última data, ou escolha “Continua, sem data final”.";
  }

  return f.primeiro && f.ultimo && f.ultimo < f.primeiro ? "A data final vem antes da inicial." : undefined;
}

function erroDoHorario(f: Formulario): string | undefined {
  if (!f.comHorario) {
    return undefined;
  }

  if (!f.horaInicio || !f.horaFim) {
    return "Informe o horário de início e de fim.";
  }

  return f.horaInicio === f.horaFim ? "Início e fim do horário não podem ser iguais." : undefined;
}

/** What the editor can tell before sending (the server checks the same and has the last word). `nova`: products are chosen only when the rule is created. `terminaEmData`: the person chose to end it on a date. */
export function validar(f: Formulario, nova: boolean, terminaEmData = false): Erros {
  const achados = {
    nome: f.nome.trim() === "" ? "Dê um nome à regra." : undefined,
    desconto: erroDoDesconto(f),
    produtos: nova ? erroDosProdutos(f) : undefined,
    primeiro: f.quando === "pontual" && !f.primeiro ? "Informe o dia." : undefined,
    ultimo: erroDaUltima(f, terminaEmData),
    dias: f.quando === "recorrente" && f.dias.length === 0 ? "Marque ao menos um dia da semana." : undefined,
    horario: erroDoHorario(f),
  };
  return Object.fromEntries(Object.entries(achados).filter(([, texto]) => texto !== undefined));
}

/** What the person reads for each refusal of the promotion routes. The code never reaches the screen, and a 403 never says why. */
export function mensagemDeErro(status: number, codigo: string | undefined): string {
  if (status === 403) {
    return "Você não tem permissão para isso.";
  }

  switch (codigo) {
    case "invalido":
      return "O servidor não aceitou a regra. Confira os campos.";
    case "produto-invalido":
      return "Um dos produtos não existe mais no cardápio. Escolha de novo.";
    case "nao-encontrada":
      return "Esta regra não está mais disponível nesta unidade.";
    default:
      return "Não foi possível salvar. Tente de novo.";
  }
}

/** Inside the days and the hours at this wall clock. A window that ends before it starts belongs to the day it started (the server's rule, ADR-020). */
function naJanela(r: Regra, agora: Date): boolean {
  const dia = agora.getDay();
  if (r.horaInicio === null || r.horaFim === null) {
    return r.dias.includes(dia);
  }

  const h = hora(agora);
  if (r.horaInicio < r.horaFim) {
    return r.dias.includes(dia) && h >= r.horaInicio && h < r.horaFim;
  }

  return h >= r.horaInicio ? r.dias.includes(dia) : h < r.horaFim && r.dias.includes((dia + 6) % 7);
}

/** What the list says about a rule now, on the device's clock (the server judges again, on the unit's clock, at every launch). */
export function situacao(r: Regra, agora: Date): Situacao {
  if (!r.ativo) {
    return "desativada";
  }

  if (r.validoAte !== null && agora >= new Date(r.validoAte)) {
    return "encerrada";
  }

  if (r.validoDe !== null && agora < new Date(r.validoDe)) {
    return "agendada";
  }

  return naJanela(r, agora) ? "agora" : "fora";
}
