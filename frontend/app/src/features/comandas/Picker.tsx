import {
  Button,
  formatBRL,
  Icon,
  Notice,
  Skeleton,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { type KeyboardEvent, type ReactNode, useEffect, useId, useRef, useState } from "react";
import { textoDaProducao } from "../estoque/fichas";
import { api } from "../sessao/sessao";
import { lancamentoRapido } from "./atalhos";
import { BUSCA_MAXIMA, buscarProdutos, type Categoria, type Produto, useBusca, useGruposDoProduto } from "./cardapio";
import { exigeEscolha } from "./opcoes";

interface Props {
  produtos: readonly Produto[];
  /** What this waiter launches most (best first). */
  favoritos?: readonly Produto[];
  /** What the unit sells most (best first). */
  frequentes: readonly Produto[];
  categorias: readonly Categoria[];
  /** Units staged per product, to show how many are already in the round. */
  quantidades: ReadonlyMap<string, number>;
  onAdicionar: (produto: Produto, quantidade?: number) => void;
  /** The computer: product cards, arrows and Enter on the search, "3 chope", the search focused. Elsewhere: rows with ×N and +. */
  computador?: boolean;
  /** Computer: Enter with the search empty sends the staged round; absent when there is none. */
  onEnviar?: (() => void) | undefined;
  /** Opens the item sheet (add-ons, note, quantity) for a product that offers add-ons. */
  onOpcoes: (produto: Produto) => void;
  /** "×N" on a row (phone and tablet): opens the quantity sheet; absent, the row has no such button. */
  onQuantidade?: ((produto: Produto) => void) | undefined;
  carregando: boolean;
  erro: boolean;
  onTentarDeNovo: () => void;
  /** "Última vez nesta mesa": shown on top of the first tab, only when the server had something. */
  topo?: ReactNode;
  /** The search is answered by the server when it can (code first). */
  buscaNoServidor?: boolean;
}

/** The wait before a typed term goes to the server: the local filter answers at once in the meantime. */
const ESPERA_DA_BUSCA_MS = 200;
const SEM_FAVORITOS: readonly Produto[] = [];

interface ItemProps {
  produto: Produto;
  quantidade: number;
  /** How many can still be made, or "Sem ficha"; absent while the house has no recipes. */
  producao: string | undefined;
  /** The product Enter would add (computer). */
  destaque: boolean;
  computador: boolean;
  onAdicionar: () => void;
  onOpcoes: () => void;
  onQuantidade: (() => void) | undefined;
}

/** One product: a card of the grid on the computer, a row with ×N and + on the phone and the tablet. */
function ItemDoCardapio({
  produto,
  quantidade,
  producao,
  destaque,
  computador,
  onAdicionar,
  onOpcoes,
  onQuantidade,
}: ItemProps) {
  // The groups are read once per product (cached): they tell the item whether to offer the add-ons button. A failed read just hides the button; the tap decides again.
  const grupos = useGruposDoProduto(produto.id, !produto.indisponivel);
  const temOpcoes = (grupos.data?.length ?? 0) > 0 && !produto.indisponivel;
  const idDoDetalhe = useId();
  const nome = <span className="produto-nome">{produto.nome}</span>;
  const contagem = (
    <span className="produto-qtd f4-num" aria-hidden={quantidade === 0}>
      {quantidade > 0 ? `${quantidade}×` : ""}
    </span>
  );
  const detalhe = (
    <span className="produto-meta" id={idDoDetalhe}>
      <span className="f4-num">cód. {produto.codigo}</span>
      <span className="produto-preco f4-num">{formatBRL(produto.precoCentavos)}</span>
      {produto.indisponivel ? <ToneBadge tone="warning">Acabou</ToneBadge> : null}
      {producao ? <span className="f4-num">{producao}</span> : null}
      {temOpcoes && grupos.data && exigeEscolha(grupos.data) ? (
        <span className="produto-escolha">Escolha opções</span>
      ) : null}
    </span>
  );
  const opcoes = temOpcoes ? (
    <button type="button" className="produto-opcoes" aria-label={`Opções de ${produto.nome}`} onClick={onOpcoes}>
      <Icon name="more" size={18} />
    </button>
  ) : null;

  if (computador) {
    return (
      <li
        className="produto-cartao"
        data-acabou={produto.indisponivel ? "true" : undefined}
        data-destaque={destaque || undefined}
        data-opcoes={temOpcoes ? "true" : undefined}
      >
        <div className="produto-card">
          {produto.indisponivel ? (
            nome
          ) : (
            // The button is the name, stretched over the whole card: its accessible name holds all of its visible text, and the code and price describe it.
            <button
              type="button"
              className="produto-alvo"
              aria-label={`Adicionar ${produto.nome}`}
              aria-describedby={idDoDetalhe}
              onClick={onAdicionar}
            >
              {nome}
            </button>
          )}
          {detalhe}
          {contagem}
        </div>
        {opcoes}
      </li>
    );
  }

  return (
    <li className="produto-linha" data-acabou={produto.indisponivel ? "true" : undefined}>
      <span className="produto-texto">
        {nome}
        {detalhe}
      </span>
      {contagem}
      {opcoes}
      {onQuantidade && !produto.indisponivel ? (
        <button
          type="button"
          className="produto-varios"
          aria-label={`×N: quantidade de ${produto.nome}`}
          onClick={onQuantidade}
        >
          ×N
        </button>
      ) : null}
      {produto.indisponivel ? null : (
        <button type="button" className="produto-mais" aria-label={`Adicionar ${produto.nome}`} onClick={onAdicionar}>
          <Icon name="plus" size={22} />
        </button>
      )}
    </li>
  );
}

/** Search, category tabs (favorites first) and the products. Adding is one tap per unit; nothing is sent from a product. */
export function Picker({
  produtos,
  favoritos = SEM_FAVORITOS,
  frequentes,
  categorias,
  quantidades,
  onAdicionar,
  onOpcoes,
  onQuantidade,
  onEnviar,
  carregando,
  erro,
  onTentarDeNovo,
  topo,
  buscaNoServidor = true,
  computador = false,
}: Props) {
  const [busca, setBusca] = useState("");
  const [termo, setTermo] = useState("");
  const [numerico, setNumerico] = useState(false);
  const [aba, setAba] = useState<string | null>(null);
  const [marcado, setMarcado] = useState(0);
  const campo = useRef<HTMLInputElement>(null);
  const idDaAjuda = useId();
  // On the computer "3 chope" is three of what "chope" finds, so the number is not part of the search.
  const pedido = computador ? lancamentoRapido(busca) : null;
  const consulta = pedido?.termo ?? busca;
  useEffect(() => {
    const timer = window.setTimeout(() => setTermo(consulta), ESPERA_DA_BUSCA_MS);
    return () => window.clearTimeout(timer);
  }, [consulta]);
  const noServidor = useBusca(termo, buscaNoServidor && termo.trim() !== "" && termo === consulta);
  // Without signal or permission nothing is shown: the launch never depends on it.
  const producoes = useQuery({
    queryKey: ["estoque", "producao"],
    queryFn: async () => (await api.GET("/estoque/producao")).data ?? [],
  }).data;
  const producaoDe = (id: string) => {
    const achada = producoes?.find((x) => x.produtoId === id);
    return producoes?.length ? textoDaProducao(achada ? achada.quantidade : undefined) : undefined;
  };
  // The computer's window opens with the search ready for typing.
  useEffect(() => {
    if (computador && !carregando) {
      campo.current?.focus();
    }
  }, [computador, carregando]);

  if (carregando) {
    return <Skeleton rows={4} label="Carregando o cardápio" />;
  }

  if (erro) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={onTentarDeNovo}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar o cardápio.
      </Notice>
    );
  }

  const naAba = favoritos.length > 0 || frequentes.length > 0 || topo !== undefined;
  const abaAtiva = aba ?? (naAba ? "favoritos" : (categorias[0]?.id ?? "favoritos"));
  const buscando = busca.trim() !== "";
  // The server's order (exact code first) once it answered for the text on the screen; until then, and with no signal, the local filter of the loaded menu.
  const resultados = noServidor.data && termo === consulta ? noServidor.data : buscarProdutos(produtos, consulta);
  const maisVendidos = frequentes.filter((f) => !favoritos.some((v) => v.id === f.id));
  const disponiveis = resultados.filter((p) => !p.indisponivel);
  const destaque = computador && buscando ? disponiveis[Math.min(marcado, disponiveis.length - 1)] : undefined;

  function limpar() {
    setBusca("");
    setTermo("");
    setMarcado(0);
  }

  // Computer: arrows choose, Enter adds the chosen one, Enter on the empty field sends. Phone and tablet: only an exact short code acts on Enter; a name needs the +.
  function aoTeclar(e: KeyboardEvent<HTMLInputElement>) {
    if (e.key === "Escape") {
      limpar();
      return;
    }

    if (destaque && (e.key === "ArrowDown" || e.key === "ArrowUp")) {
      e.preventDefault();
      const passo = e.key === "ArrowDown" ? 1 : -1;
      setMarcado((disponiveis.indexOf(destaque) + passo + disponiveis.length) % disponiveis.length);
      return;
    }

    if (e.key !== "Enter") {
      return;
    }

    e.preventDefault();
    if (computador) {
      if (destaque) {
        onAdicionar(destaque, pedido?.quantidade);
        limpar();
      } else if (!buscando && !e.repeat) {
        onEnviar?.();
      }

      return;
    }

    const digitado = busca.trim().toLowerCase();
    const exato = disponiveis.find((p) => p.codigo.toLowerCase() === digitado);
    if (exato) {
      onAdicionar(exato);
      limpar();
    }
  }

  const lista = (itens: readonly Produto[]) => (
    <ul className={computador ? "produto-grade" : "produto-lista"}>
      {itens.map((p) => (
        <ItemDoCardapio
          key={p.id}
          produto={p}
          quantidade={quantidades.get(p.id) ?? 0}
          producao={producaoDe(p.id)}
          destaque={p.id === destaque?.id}
          computador={computador}
          onAdicionar={() => onAdicionar(p)}
          onOpcoes={() => onOpcoes(p)}
          onQuantidade={onQuantidade ? () => onQuantidade(p) : undefined}
        />
      ))}
    </ul>
  );

  const ajuda = destaque
    ? `Enter adiciona ${pedido?.quantidade ?? 1}× ${destaque.nome}. Setas escolhem outro.`
    : onEnviar
      ? "Com a busca vazia, Enter envia os itens para enviar."
      : "Digite o nome ou o código. Um número antes muda a quantidade.";
  const primeiraAba = computador ? "Favoritos" : "Frequentes";

  return (
    <section className="picker" aria-label="Cardápio">
      <div className="picker-busca">
        <div className="f4-search">
          <label htmlFor="busca-produtos" className="f4-visually-hidden">
            Buscar produto
          </label>
          <span className="f4-search-icon">
            <Icon name="search" />
          </span>
          {/* Not the design system's SearchField: that one fixes `inputMode`, and this field switches to the numeric keypad. */}
          <input
            ref={campo}
            id="busca-produtos"
            className="f4-input"
            type="search"
            inputMode={numerico ? "numeric" : "search"}
            enterKeyHint="go"
            placeholder={computador ? "Produto ou código, ex.: 3 chope" : "Buscar produto (ex.: chope)"}
            autoComplete="off"
            maxLength={BUSCA_MAXIMA}
            aria-describedby={computador ? idDaAjuda : undefined}
            value={busca}
            onChange={(e) => {
              setBusca(e.target.value);
              setMarcado(0);
            }}
            onKeyDown={aoTeclar}
          />
        </div>
        {computador ? null : (
          <button
            type="button"
            className="picker-codigo"
            aria-pressed={numerico}
            aria-label="123, teclado numérico para o código"
            onClick={() => setNumerico((v) => !v)}
          >
            123
          </button>
        )}
      </div>
      {computador ? (
        <p id={idDaAjuda} className="picker-ajuda" aria-live="polite">
          {ajuda}
        </p>
      ) : null}

      <div className="picker-rolagem">
        {buscando ? (
          resultados.length === 0 ? (
            <p className="comanda-vazio">Nada com “{consulta.trim()}”. Tente o código do produto.</p>
          ) : (
            <>
              <p className="f4-visually-hidden" role="status">
                {resultados.length === 1 ? "1 produto encontrado" : `${resultados.length} produtos encontrados`}
              </p>
              {lista(resultados)}
            </>
          )
        ) : (
          <Tabs value={abaAtiva} onValueChange={setAba}>
            <TabList aria-label="Categorias">
              <Tab value="favoritos">{primeiraAba}</Tab>
              {categorias.map((c) => (
                <Tab key={c.id} value={c.id}>
                  {c.nome}
                </Tab>
              ))}
            </TabList>
            <TabPanel value="favoritos">
              {topo}
              {favoritos.length === 0 && maisVendidos.length === 0 ? (
                <p className="comanda-vazio">Ainda não há favoritos. Use a busca ou uma categoria.</p>
              ) : null}
              {favoritos.length > 0 ? (
                <>
                  <h3 className="picker-secao">Seus favoritos</h3>
                  {lista(favoritos)}
                </>
              ) : null}
              {maisVendidos.length > 0 ? (
                <>
                  <h3 className="picker-secao">Mais vendidos</h3>
                  {lista(maisVendidos)}
                </>
              ) : null}
            </TabPanel>
            {categorias.map((c) => (
              <TabPanel key={c.id} value={c.id}>
                {lista(produtos.filter((p) => p.categoriaId === c.id))}
              </TabPanel>
            ))}
          </Tabs>
        )}
      </div>
    </section>
  );
}
