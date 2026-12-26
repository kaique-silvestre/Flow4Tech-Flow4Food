/** What the dashboard says, kept apart from how it is drawn: the words of the widgets and of the to-do list, the numbers, the heat map. Nothing here decides who sees what: the server does. */

/** The numbers of the contract arrive as number or string (int64): one place turns them into numbers. */
export const num = (valor: number | string | null | undefined): number => Number(valor ?? 0);

interface InfoDoWidget {
  titulo: string;
  /** One line for the configuration screen. */
  descricao: string;
}

/** The widgets the server catalogs, in the order the screen draws them. A key this file does not know is shown by the key itself. */
const WIDGETS: Readonly<Record<string, InfoDoWidget>> = {
  placar: { titulo: "Faturamento", descricao: "Vendas líquidas de hoje, de ontem, do mês e do mês anterior." },
  "saude-do-dia": {
    titulo: "Saúde do dia",
    descricao: "Vendas, comandas fechadas, ticket médio e, com permissão, custo e lucro.",
  },
  "comandas-abertas": { titulo: "Comandas abertas", descricao: "Quantas estão abertas e as que estão há mais tempo." },
  "por-hora": { titulo: "Faturamento por hora", descricao: "O total das comandas fechadas hoje em cada hora." },
  "mapa-de-calor": {
    titulo: "Mapa de calor",
    descricao: "Comandas fechadas por dia da semana e hora, nas últimas semanas.",
  },
  "formas-de-pagamento": {
    titulo: "Formas de pagamento",
    descricao: "O valor líquido de cada forma de pagamento hoje.",
  },
  garcons: { titulo: "Garçons", descricao: "Quem mais vendeu hoje e no mês." },
  "top-produtos": { titulo: "Mais vendidos", descricao: "Os produtos que mais faturaram hoje." },
  "estoque-atencao": { titulo: "Estoque em atenção", descricao: "Insumos zerados ou abaixo do mínimo." },
  "compras-agendadas": {
    titulo: "Compras agendadas",
    descricao: "Compras previstas para chegar e ainda sem recebimento.",
  },
  "cortesias-e-perdas": { titulo: "Cortesias e perdas do mês", descricao: "Quantas houve e quanto valem." },
  comissoes: { titulo: "Comissões em aberto", descricao: "O que a casa deve de comissão aos garçons." },
  "historico-diario": { titulo: "Últimos dias", descricao: "O faturamento líquido de cada dia recente." },
  "resumo-anual": { titulo: "Resumo do ano", descricao: "O faturamento líquido de cada mês do ano." },
};

export const tituloDoWidget = (id: string) => WIDGETS[id]?.titulo ?? id;
export const descricaoDoWidget = (id: string) => WIDGETS[id]?.descricao ?? "";

type GravidadeDaPendencia = "alerta" | "atencao";

interface InfoDaPendencia {
  singular: string;
  plural: string;
  gravidade: GravidadeDaPendencia;
  /** The words on the link that goes to the screen where it is solved. */
  acao: string;
}

const PENDENCIAS: Readonly<Record<string, InfoDaPendencia>> = {
  "pedidos-atrasados": {
    singular: "pedido na cozinha ou no bar passou do tempo-alvo",
    plural: "pedidos na cozinha ou no bar passaram do tempo-alvo",
    gravidade: "alerta",
    acao: "Ver fila",
  },
  "estoque-baixo": {
    singular: "insumo abaixo do mínimo",
    plural: "insumos abaixo do mínimo",
    gravidade: "alerta",
    acao: "Ver estoque",
  },
  "contas-atrasadas": {
    singular: "conta atrasada",
    plural: "contas atrasadas",
    gravidade: "alerta",
    acao: "Ver contas",
  },
  "contas-vencendo": {
    singular: "conta vencendo em breve",
    plural: "contas vencendo em breve",
    gravidade: "atencao",
    acao: "Ver contas",
  },
  "caixa-aberto-ha-muito-tempo": {
    singular: "caixa aberto há muito tempo",
    plural: "caixas abertos há muito tempo",
    gravidade: "atencao",
    acao: "Abrir caixa",
  },
  "divergencias-a-aprovar": {
    singular: "diferença de caixa a aprovar",
    plural: "diferenças de caixa a aprovar",
    gravidade: "alerta",
    acao: "Ver caixa",
  },
  "compras-a-receber": {
    singular: "compra prevista para chegar, sem recebimento",
    plural: "compras previstas para chegar, sem recebimento",
    gravidade: "atencao",
    acao: "Ver compras",
  },
  "comissoes-a-pagar": {
    singular: "comissão a pagar",
    plural: "comissões a pagar",
    gravidade: "atencao",
    acao: "Ver comissões",
  },
};

export interface PendenciaDoServidor {
  tipo: string;
  quantidade: number | string;
  valorCentavos: number | string | null;
  rota: string;
  desde: string | null;
}

export interface PendenciaPronta {
  chave: string;
  quantidade: number;
  texto: string;
  gravidade: GravidadeDaPendencia;
  acao: string;
  valorCentavos: number | null;
  desde: string | null;
  /** The route the server gave, only when it is a path of this app. */
  rota: string | null;
}

/** An address of this app only: a path, never a full URL or a protocol-relative one. */
export function rotaSegura(rota: string): string | null {
  return /^\/[\w\-/]*(\?[\w\-=&%.]*)?$/.test(rota) && !rota.startsWith("//") ? rota : null;
}

/** The server's to-do list in words, the urgent ones first (the order inside each kind is the server's). */
export function prepararPendencias(lista: readonly PendenciaDoServidor[]): PendenciaPronta[] {
  return lista
    .map((p) => {
      const quantidade = num(p.quantidade);
      const info = PENDENCIAS[p.tipo];
      return {
        chave: p.tipo,
        quantidade,
        texto: info ? (quantidade === 1 ? info.singular : info.plural) : quantidade === 1 ? "pendência" : "pendências",
        gravidade: info?.gravidade ?? "atencao",
        acao: info?.acao ?? "Resolver",
        valorCentavos: p.valorCentavos === null ? null : num(p.valorCentavos),
        desde: p.desde,
        rota: rotaSegura(p.rota),
      } satisfies PendenciaPronta;
    })
    .filter((p) => p.quantidade > 0)
    .sort((a, b) => (a.gravidade === b.gravidade ? 0 : a.gravidade === "alerta" ? -1 : 1));
}

export function resumoDasPendencias(quantidade: number): string {
  return quantidade === 0
    ? "Tudo em dia"
    : `${quantidade} ${quantidade === 1 ? "item pedindo" : "itens pedindo"} atenção`;
}

/** "1h 12min", "45min", "agora". */
export function duracao(minutos: number): string {
  if (minutos < 1) {
    return "agora";
  }

  const h = Math.floor(minutos / 60);
  const m = Math.round(minutos % 60);
  return h === 0 ? `${m}min` : m === 0 ? `${h}h` : `${h}h ${String(m).padStart(2, "0")}min`;
}

/** The change from `base` to `atual` as words, or null when there is nothing to compare with (a base of zero says nothing). */
export function variacao(atual: number, base: number, contra: string): string | null {
  if (base <= 0) {
    return null;
  }

  const pct = Math.round(((atual - base) / base) * 100);
  if (pct === 0) {
    return `Igual a ${contra}`;
  }

  return `${pct > 0 ? "+" : "−"}${Math.abs(pct)}% sobre ${contra}`;
}

/** Basis points (3000) as a percentage ("30%", "27,5%"). */
export function pontosBaseEmPorcento(pontos: number): string {
  return `${new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 1 }).format(pontos / 100)}%`;
}

const PAGAMENTOS: Readonly<Record<string, string>> = {
  dinheiro: "Dinheiro",
  pix: "Pix",
  credito: "Crédito",
  debito: "Débito",
  "vale-refeicao": "Vale-refeição",
  fiado: "Fiado",
  voucher: "Voucher",
};

export const rotuloDoPagamento = (chave: string) => PAGAMENTOS[chave] ?? chave;

export const DIAS = ["domingo", "segunda", "terça", "quarta", "quinta", "sexta", "sábado"] as const;
export const DIAS_CURTOS = ["Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb"] as const;
export const MESES = ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"] as const;

interface CelulaDoCalor {
  dia: number;
  hora: number;
  comandas: number;
  /** 0 to 1 against the busiest cell. */
  intensidade: number;
}

export interface MapaPronto {
  horas: number[];
  /** One row per day of the week (0 Sunday), one cell per hour of `horas`. */
  linhas: { dia: number; celulas: CelulaDoCalor[] }[];
  maior: CelulaDoCalor | null;
}

/** The days x hours matrix of the closed comandas, cut to the hours the house actually sold in. */
export function prepararMapa(
  pontos: readonly { diaDaSemana: number | string; hora: number | string; comandas: number | string }[],
): MapaPronto {
  const celulas = pontos
    .map((p) => ({ dia: num(p.diaDaSemana), hora: num(p.hora), comandas: num(p.comandas) }))
    .filter((p) => p.comandas > 0);
  if (celulas.length === 0) {
    return { horas: [], linhas: [], maior: null };
  }

  const maxComandas = Math.max(...celulas.map((c) => c.comandas));
  const primeira = Math.min(...celulas.map((c) => c.hora));
  const ultima = Math.max(...celulas.map((c) => c.hora));
  const horas = Array.from({ length: ultima - primeira + 1 }, (_, i) => primeira + i);
  const por = new Map(celulas.map((c) => [`${c.dia}-${c.hora}`, c.comandas]));
  const linhas = DIAS.map((_, dia) => ({
    dia,
    celulas: horas.map((hora) => {
      const comandas = por.get(`${dia}-${hora}`) ?? 0;
      return { dia, hora, comandas, intensidade: comandas / maxComandas };
    }),
  }));
  const maior = linhas
    .flatMap((l) => l.celulas)
    .reduce<CelulaDoCalor | null>((m, c) => (c.comandas > (m?.comandas ?? 0) ? c : m), null);
  return { horas, linhas, maior };
}

/** "quarta-feira, 9 de dezembro" from an ISO day. */
export function dataLonga(dia: string): string {
  const [a, m, d] = dia.split("-").map(Number);
  const data = new Date(Date.UTC(a ?? 1970, (m ?? 1) - 1, d ?? 1));
  return new Intl.DateTimeFormat("pt-BR", { weekday: "long", day: "numeric", month: "long", timeZone: "UTC" }).format(
    data,
  );
}

export function dataCurta(dia: string): string {
  const [, m, d] = dia.split("-");
  return `${d}/${m}`;
}
