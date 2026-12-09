import { Button, formatBRL, SearchField, Switch, ToneBadge } from "@flow4tech/design-system";
import { ChipsDeSituacao, type PropsDosProdutos, peloFiltro, SEM_FILTRO, SeloDeSituacao, SemResultado } from "./comum";
import { agrupar, type CategoriaGestao, type ProdutoGestao, situacaoDe } from "./logica";

type Linha = Pick<PropsDosProdutos, "emCurso" | "erros" | "onAlterar" | "onAbrir"> & {
  produto: ProdutoGestao;
  onEditar: (id: string) => void;
  podePreco: boolean;
};

function LinhaDoProduto({ produto, emCurso, erros, onAlterar, onAbrir, onEditar, podePreco }: Linha) {
  const qual = emCurso?.id === produto.id ? emCurso.qual : null;
  const erro = erros[produto.id];
  const situacao = situacaoDe(produto);
  const temSelo = situacao !== "disponivel" || produto.promocao !== null || produto.precoDaUnidadeCentavos !== null;
  return (
    <li className="cdp-linha" data-parado={situacao !== "disponivel" ? "true" : undefined}>
      <div className="cdp-topo">
        <span>
          {produto.nome}
          <small>{produto.codigo}</small>
        </span>
        <span className="f4-num">{formatBRL(produto.precoEfetivoCentavos)}</span>
      </div>
      {temSelo ? (
        <div>
          {produto.indisponivel ? <SeloDeSituacao situacao="acabou" /> : null}
          {produto.semEstoque ? <SeloDeSituacao situacao="sem-estoque" /> : null}
          {!produto.ativo ? <SeloDeSituacao situacao="inativo" /> : null}
          {produto.promocao ? <ToneBadge tone="success">Promoção</ToneBadge> : null}
          {produto.precoDaUnidadeCentavos !== null ? <ToneBadge tone="neutral">Preço da unidade</ToneBadge> : null}
        </div>
      ) : null}
      <div>
        <Switch
          label="Acabou"
          aria-label={`Acabou: ${produto.nome}`}
          checked={produto.indisponivel}
          loading={qual === "acabou"}
          disabled={qual !== null}
          error={erro !== undefined}
          onCheckedChange={(indisponivel) => onAlterar(produto, { indisponivel })}
        />
        <Switch
          label="Ativo"
          aria-label={`Ativo: ${produto.nome}`}
          checked={produto.ativo}
          loading={qual === "ativo"}
          disabled={qual !== null}
          error={erro !== undefined}
          onCheckedChange={(ativo) => onAlterar(produto, { ativo })}
        />
        <span className="cdp-acoes">
          <Button variant="ghost" aria-label={`Editar ${produto.nome}`} onClick={() => onEditar(produto.id)}>
            Editar
          </Button>
          {podePreco ? (
            <Button variant="secondary" aria-label={`Preço de ${produto.nome}`} onClick={() => onAbrir(produto.id)}>
              Preço
            </Button>
          ) : null}
        </span>
      </div>
      {erro ? (
        <p role="alert" className="f4-field-error">
          {erro}
        </p>
      ) : null}
    </li>
  );
}

/** The menu on the phone: grouped by category, with the two switches and the price on each row. */
export function ProdutosLista({
  categorias,
  produtos,
  filtro,
  onFiltrar,
  ...linha
}: PropsDosProdutos & {
  categorias: readonly CategoriaGestao[];
  onEditar: (id: string) => void;
  podePreco: boolean;
}) {
  const grupos = agrupar(peloFiltro(produtos, filtro), categorias);
  return (
    <>
      <SearchField
        label="Buscar produto"
        placeholder="Buscar por nome ou código"
        value={filtro.busca}
        onChange={(e) => onFiltrar({ ...filtro, busca: e.target.value })}
      />
      <ChipsDeSituacao
        produtos={produtos}
        valor={filtro.situacao}
        onEscolher={(situacao) => onFiltrar({ ...filtro, situacao })}
      />
      {grupos.length === 0 ? <SemResultado busca={filtro.busca} onLimpar={() => onFiltrar(SEM_FILTRO)} /> : null}
      {grupos.map((grupo) => (
        <section key={grupo.id} aria-labelledby={`grupo-${grupo.id}`}>
          <h2 id={`grupo-${grupo.id}`} className="cdp-grupo" data-nivel={grupo.nivel}>
            {grupo.nome}
          </h2>
          {grupo.produtos.length > 0 ? (
            <ul className="cdp-lista" aria-label={grupo.nome}>
              {grupo.produtos.map((produto) => (
                <LinhaDoProduto key={produto.id} produto={produto} {...linha} />
              ))}
            </ul>
          ) : null}
        </section>
      ))}
    </>
  );
}
