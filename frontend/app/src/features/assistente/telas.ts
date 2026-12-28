import { abas, type TabItem } from "../../shell/abas";

interface Tela {
  nome: string;
  caminho: string;
  /** Any one of them opens the screen; one with an area only counts while the area is on. */
  aberturas: { permissao: string; area?: string }[];
  /** The switchable area the screen belongs to. */
  area?: string;
  /** Other words for what is inside. */
  tambem?: string;
}

function daAba({ to, label, permissao, ouPermissoes = [], ouNaArea, funcionalidade, tambem }: TabItem): Tela {
  return {
    nome: label,
    caminho: to,
    aberturas: [
      ...[permissao, ...ouPermissoes].map((p) => ({ permissao: p })),
      ...(ouNaArea?.permissoes ?? []).map((p) => ({ permissao: p, area: ouNaArea?.funcionalidade })),
    ],
    ...(funcionalidade ? { area: funcionalidade } : {}),
    ...(tambem ? { tambem } : {}),
  };
}

/** What lives inside a screen and people ask for by its own name. */
const DENTRO: readonly Tela[] = [
  {
    nome: "DRE",
    caminho: "/gestao/relatorios?aba=dre",
    aberturas: [{ permissao: "financeiro:ver-dre" }],
    area: "relatorios",
    tambem: "resultado do mês, lucro ou prejuízo da casa",
  },
  {
    nome: "Ranking de eventos",
    caminho: "/gestao/relatorios?aba=eventos",
    aberturas: [{ permissao: "evento:ver-resultado", area: "resultado-de-evento" }],
    area: "relatorios",
    tambem: "qual atração ou tipo de evento dá mais resultado",
  },
  {
    nome: "Contas a receber",
    caminho: "/gestao/financeiro?aba=receber",
    aberturas: [{ permissao: "conta-receber:ver" }],
    area: "financeiro",
  },
  {
    nome: "Orçamento",
    caminho: "/gestao/financeiro?aba=orcamento",
    aberturas: [{ permissao: "orcamento:ver", area: "orcamento" }],
    area: "financeiro",
  },
  {
    nome: "Lucro por produto",
    caminho: "/salao/cardapio?aba=lucro",
    aberturas: [{ permissao: "margem:ver", area: "margem" }],
    area: "cardapio",
    tambem: "margem",
  },
  {
    nome: "A pedir",
    caminho: "/gestao/compras?aba=a-pedir",
    aberturas: [{ permissao: "compra:criar" }],
    area: "compras",
    tambem: "o que falta comprar, por fornecedor",
  },
  {
    nome: "Inventário",
    caminho: "/gestao/inventario",
    aberturas: [{ permissao: "estoque:inventario-contar" }],
    area: "estoque",
    tambem: "contagem de estoque",
  },
];

/** Every screen the assistant may offer. The server ships a copy of this list, generated and checked by `conhecimento-do-assistente.test.ts`; nothing of it is in the app's bundle. */
export const telasDoAssistente: readonly Tela[] = [...abas.map(daAba), ...DENTRO];
