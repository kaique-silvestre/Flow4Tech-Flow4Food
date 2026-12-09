import { Button, Chip, EmptyState, ToneBadge } from "@flow4tech/design-system";
import {
  arvoreDeCategorias,
  type CategoriaGestao,
  filtrar,
  type Mudanca,
  type ProdutoGestao,
  type Situacao,
  situacaoDe,
} from "./logica";

export interface Filtro {
  busca: string;
  situacao: Situacao | "todos";
}

export const SEM_FILTRO: Filtro = { busca: "", situacao: "todos" };

/** Which control of which product is waiting for the server, if any. */
export type EmCurso = { id: string; qual: "acabou" | "ativo" } | null;

/** What the phone list and the table both receive: the data, the search and status filter, and the writes of one tap. */
export interface PropsDosProdutos {
  produtos: readonly ProdutoGestao[];
  filtro: Filtro;
  onFiltrar: (filtro: Filtro) => void;
  emCurso: EmCurso;
  erros: Record<string, string>;
  onAlterar: (produto: ProdutoGestao, mudanca: Mudanca) => void;
  /** Opens the sheet (phone) or the window of the product. */
  onAbrir: (id: string) => void;
}

export function peloFiltro(produtos: readonly ProdutoGestao[], filtro: Filtro): ProdutoGestao[] {
  return filtrar(produtos, filtro.busca).filter(
    (p) => filtro.situacao === "todos" || situacaoDe(p) === filtro.situacao,
  );
}

export const NOME_DA_SITUACAO: Record<Situacao, string> = {
  disponivel: "Disponível",
  acabou: "Acabou",
  "sem-estoque": "Sem estoque",
  inativo: "Inativo",
};

const TOM = { disponivel: "success", acabou: "alert", "sem-estoque": "alert", inativo: "neutral" } as const;

export function SeloDeSituacao({ situacao }: { situacao: Situacao }) {
  return <ToneBadge tone={TOM[situacao]}>{NOME_DA_SITUACAO[situacao]}</ToneBadge>;
}

const CHIPS: [Filtro["situacao"], string][] = [
  ["todos", "Todos"],
  ["disponivel", "Disponíveis"],
  ["acabou", "Acabou"],
  ["sem-estoque", "Sem estoque"],
  ["inativo", "Inativos"],
];

/** The status filter, each chip with its tally over the whole menu. */
export function ChipsDeSituacao({
  produtos,
  valor,
  onEscolher,
}: {
  produtos: readonly ProdutoGestao[];
  valor: Filtro["situacao"];
  onEscolher: (situacao: Filtro["situacao"]) => void;
}) {
  return (
    <fieldset className="cdp-chips" aria-label="Situação">
      {CHIPS.map(([chave, rotulo]) => (
        <Chip
          key={chave}
          count={chave === "todos" ? produtos.length : produtos.filter((p) => situacaoDe(p) === chave).length}
          selected={valor === chave}
          onClick={() => onEscolher(chave)}
        >
          {rotulo}
        </Chip>
      ))}
    </fieldset>
  );
}

export function SemResultado({ busca, onLimpar }: { busca: string; onLimpar: () => void }) {
  const termo = busca.trim();
  return (
    <EmptyState
      title="Nenhum produto encontrado"
      action={
        <Button variant="secondary" onClick={onLimpar}>
          Limpar filtros
        </Button>
      }
    >
      {termo === "" ? "Mude a busca ou os filtros." : `Nada com “${termo}”. Tente o código do produto.`}
    </EmptyState>
  );
}

/** The options of a category select: each category, with its subcategories grouped under it. `tudo` names the parent when choosing it means the whole group. */
export function OpcoesDeCategoria({
  categorias,
  tudo = false,
}: {
  categorias: readonly CategoriaGestao[];
  tudo?: boolean;
}) {
  return arvoreDeCategorias(categorias).map((pai) =>
    pai.filhas.length === 0 ? (
      <option key={pai.id} value={pai.id}>
        {pai.nome}
      </option>
    ) : (
      <optgroup key={pai.id} label={pai.nome}>
        <option value={pai.id}>{tudo ? `Tudo de ${pai.nome}` : pai.nome}</option>
        {pai.filhas.map((filha) => (
          <option key={filha.id} value={filha.id}>
            {filha.nome}
          </option>
        ))}
      </optgroup>
    ),
  );
}
