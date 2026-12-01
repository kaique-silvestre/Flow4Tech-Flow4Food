import { Button, Checkbox, formatBRL, Notice, SearchField, Select, Skeleton } from "@flow4tech/design-system";
import { useState } from "react";
import { buscarProdutos, type Produto, useCategorias } from "../comandas/cardapio";
import { type Regra, textoDosProdutos } from "./logica";

/** The prototype offers up to 20 units of a product in one set. */
const MAXIMO = 20;

/** The menu as the editor can use it: `permitido` false = the profile cannot read it at all. */
export interface Cardapio {
  permitido: boolean;
  produtos: Produto[] | undefined;
  falhou: boolean;
  recarregar: () => void;
}

interface Props {
  cardapio: Cardapio;
  combo: boolean;
  quantidades: Readonly<Record<string, number>>;
  /** What a product would cost with the discount being typed, or null. */
  precoNovo: (precoCentavos: number) => number | null;
  /** New quantity of each product given; the others stay as they are. */
  onMudar: (novas: Record<string, number>) => void;
}

/** The price of a product; a marked one that gets a discount shows the old price struck through and the new one. */
function Preco({ de, por }: { de: number; por: number | null }) {
  return (
    <span className="pm-preco f4-num">
      {por === null ? null : (
        <>
          <span className="f4-visually-hidden">de </span>
          <s>{formatBRL(de)}</s>
          <span className="f4-visually-hidden"> por </span>{" "}
        </>
      )}
      {formatBRL(por ?? de)}
    </span>
  );
}

const marcados = (n: number, combo: boolean) => {
  if (n === 0) {
    return combo ? "Nenhum produto no combo" : "Nenhum produto marcado";
  }

  const um = combo ? "produto no combo" : "produto marcado";
  const varios = combo ? "produtos no combo" : "produtos marcados";
  return `${n} ${n === 1 ? um : varios}`;
};

/** The products of a new rule (prototype `.pm-pick`): search and category, how many are in, and one line per product: a mark, or the units of one set of a combo. */
export function SeletorDeProdutos({ cardapio, combo, quantidades, precoNovo, onMudar }: Props) {
  const [busca, setBusca] = useState("");
  const [categoria, setCategoria] = useState("");
  const categorias = useCategorias(cardapio.permitido);
  if (!cardapio.permitido) {
    return <p className="pm-nota">Seu perfil não vê o cardápio, então não dá para escolher os produtos.</p>;
  }

  const { produtos } = cardapio;
  if (produtos === undefined) {
    return cardapio.falhou ? (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={cardapio.recarregar}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar o cardápio.
      </Notice>
    ) : (
      <Skeleton rows={3} label="Carregando o cardápio" />
    );
  }

  // Only categories that have a product here: none of the choices answers an empty list by itself.
  const comProduto = (categorias.data ?? []).filter((c) => produtos.some((p) => p.categoriaId === c.id));
  const visiveis = buscarProdutos(produtos, busca).filter((p) => categoria === "" || p.categoriaId === categoria);
  const quantos = Object.values(quantidades).filter((q) => q > 0).length;
  const todos = (ids: readonly string[], quantidade: number) =>
    onMudar(Object.fromEntries(ids.map((id) => [id, quantidade])));

  return (
    <div className="pm-pick">
      <div className="pm-busca">
        <SearchField
          label="Buscar produto"
          placeholder="Buscar produto"
          value={busca}
          onChange={(e) => setBusca(e.target.value)}
        />
        <Select label="Categoria" hideLabel value={categoria} onChange={(e) => setCategoria(e.target.value)}>
          <option value="">Todas as categorias</option>
          {comProduto.map((c) => (
            <option key={c.id} value={c.id}>
              {c.nome}
            </option>
          ))}
        </Select>
      </div>
      <div className="pm-cabeca">
        <p className="pm-nota" role="status">
          {marcados(quantos, combo)}
        </p>
        {combo ? null : (
          <>
            <Button
              variant="ghost"
              size="sm"
              onClick={() =>
                todos(
                  visiveis.map((p) => p.id),
                  1,
                )
              }
            >
              Marcar os que aparecem
            </Button>
            <Button variant="ghost" size="sm" onClick={() => todos(Object.keys(quantidades), 0)}>
              Limpar
            </Button>
          </>
        )}
      </div>
      {visiveis.length === 0 ? (
        <p className="pm-nota pm-vazio">
          {busca.trim() === "" ? "Nenhum produto no cardápio." : `Nada com “${busca.trim()}”.`}
        </p>
      ) : (
        <ul className="pm-linhas" aria-label="Produtos">
          {visiveis.map((p) => {
            const quantidade = quantidades[p.id] ?? 0;
            return (
              <li key={p.id} data-marcado={quantidade > 0 || undefined}>
                {combo ? (
                  <div className="pm-linha-do-combo">
                    <input
                      className="f4-input f4-num"
                      inputMode="numeric"
                      autoComplete="off"
                      aria-label={`Quantidade de ${p.nome}`}
                      value={quantidade}
                      onFocus={(e) => e.target.select()}
                      onChange={(e) => {
                        const digitos = e.target.value.replace(/\D/g, "");
                        onMudar({ [p.id]: Math.min(MAXIMO, Number(digitos)) });
                      }}
                    />
                    <span className="pm-produto">{p.nome}</span>
                    <Preco de={p.precoCentavos} por={null} />
                  </div>
                ) : (
                  <Checkbox
                    checked={quantidade > 0}
                    onChange={(e) => onMudar({ [p.id]: e.target.checked ? 1 : 0 })}
                    label={
                      <span className="pm-rotulo">
                        <span className="pm-produto">{p.nome}</span>{" "}
                        <Preco de={p.precoCentavos} por={quantidade > 0 ? precoNovo(p.precoCentavos) : null} />
                      </span>
                    }
                  />
                )}
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}

/** The products of a rule that exists: read only, with the price each one gets from what is being typed. Without the menu there are no names, only the count. */
export function ProdutosDaRegra({
  regra,
  cardapio,
  precoNovo,
}: { regra: Regra } & Pick<Props, "precoNovo"> & { cardapio: Cardapio }) {
  const { produtos } = cardapio;
  if (produtos === undefined) {
    return <p className="pm-nota">{textoDosProdutos(regra, undefined)}</p>;
  }

  return (
    <div className="pm-pick">
      <ul className="pm-linhas" aria-label="Produtos da regra">
        {regra.produtos.map(({ produtoId, quantidade }) => {
          const p = produtos.find((x) => x.id === produtoId);
          return (
            <li key={produtoId}>
              <div className="pm-linha-do-combo">
                {regra.tipo === "combo" ? <span className="f4-num">{`${quantidade}×`}</span> : null}
                <span className="pm-produto">{p?.nome ?? "produto fora do cardápio"}</span>
                {p ? <Preco de={p.precoCentavos} por={precoNovo(p.precoCentavos)} /> : null}
              </div>
            </li>
          );
        })}
      </ul>
    </div>
  );
}
