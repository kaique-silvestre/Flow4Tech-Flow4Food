import {
  Button,
  Chip,
  type Column,
  DataTable,
  EmptyState,
  formatBRL,
  Notice,
  Pagination,
  Skeleton,
  useFaixa,
} from "@flow4tech/design-system";
import { useState } from "react";
import { usePermissoes } from "../sessao/permissoes";
import { Recusado, SEM_PERMISSAO } from "./dados";
import { JanelaDoAlvo } from "./JanelaDoAlvo";
import { nomesDaCategoria } from "./logica";
import {
  CONFIGURAR_ALVO,
  doGrupo,
  fraseDoLucro,
  type Grupo,
  type LucroDoProduto,
  origemDoAlvo,
  PORQUE,
  porcento,
  SIMULAR_PRECO,
  useLucro,
} from "./lucro";
import { Simulador } from "./Simulador";

const GRUPOS: [Grupo, string][] = [
  ["abaixo", "Abaixo do alvo"],
  ["no-alvo", "No alvo"],
  ["sem-custo", "Sem custo completo"],
];
const VAZIO: Record<Grupo, string> = {
  abaixo: "Nada abaixo do alvo agora.",
  "no-alvo": "Nenhum produto no alvo ainda.",
  "sem-custo": "Todos os produtos têm o custo completo.",
};
const POR_PAGINA = 10;

/**
 * How much each product leaves in this unit, against its target (F4-0356). The answer comes first, in a sentence; the list starts with who is farthest from the target. Products whose cost is not known in full stay
 * apart and show no number. `onAbrir` opens the product, absent for who only reads.
 */
export function LucroPorProduto({ onAbrir }: { onAbrir?: ((id: string) => void) | undefined }) {
  const lucro = useLucro();
  const celular = useFaixa() === "celular";
  const permissoes = usePermissoes();
  const podeAlvo = permissoes.pode(CONFIGURAR_ALVO);
  const podeSimular = permissoes.pode(SIMULAR_PRECO);
  const [escolhido, setEscolhido] = useState<Grupo>();
  const [pagina, setPagina] = useState(1);
  /** The target on screen: a product's (its id) or the general ones. */
  const [alvoDe, setAlvoDe] = useState<{ produto: string | null } | null>(null);
  /** What the simulator opened on: a product (its id) or the list. */
  const [simulando, setSimulando] = useState<{ produto: string | null } | null>(null);
  const [aplicados, setAplicados] = useState(0);
  const simular = (produto: string | null) => {
    setAplicados(0);
    setSimulando({ produto });
  };

  if (lucro.isPending) {
    return <Skeleton rows={6} label="Calculando o lucro dos produtos" />;
  }

  if (lucro.error instanceof Recusado) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  if (!lucro.data) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void lucro.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível calcular o lucro dos produtos.
      </Notice>
    );
  }

  const painel = lucro.data;
  const { produtos, categorias } = painel;
  if (produtos.length === 0) {
    return (
      <EmptyState title="Nenhum produto à venda">Cadastre os produtos para ver quanto cada um dá de lucro.</EmptyState>
    );
  }

  const semNumero = produtos.every((p) => p.margem === null);
  const grupo = escolhido ?? (semNumero ? "sem-custo" : "abaixo");
  const linhas = doGrupo(produtos, grupo);
  const ultima = Math.max(1, Math.ceil(linhas.length / POR_PAGINA));
  const atual = Math.min(pagina, ultima);
  const naPagina = linhas.slice((atual - 1) * POR_PAGINA, atual * POR_PAGINA);

  const nome = (p: LucroDoProduto) =>
    onAbrir ? (
      <button type="button" className="cdp-nome" aria-label={`Abrir ${p.nome}`} onClick={() => onAbrir(p.id)}>
        {p.nome}
      </button>
    ) : (
      <strong>{p.nome}</strong>
    );
  const categoriaDe = (p: LucroDoProduto) => {
    const { nome, pai } = nomesDaCategoria(categorias, p.categoriaId);
    return pai ? `${pai} › ${nome}` : nome;
  };
  const sobra = (p: LucroDoProduto) => (
    <>
      <strong className="f4-num" data-abaixo={p.situacao === "abaixo" || undefined}>
        {formatBRL(p.lucroCentavos ?? 0)}
      </strong>
      <small className="cdp-nota f4-num">{porcento(p.margem ?? 0)} do preço</small>
    </>
  );
  const alvo = (p: LucroDoProduto) => (
    <>
      <span className="f4-num">{porcento(p.alvo.percentual)}</span>
      <small className="cdp-nota">{origemDoAlvo(p.alvo, categorias)}</small>
    </>
  );
  const acoes = (p: LucroDoProduto) => (
    <span className="cdp-acoes">
      {podeSimular ? (
        <Button variant="ghost" size="sm" aria-label={`Simular preço de ${p.nome}`} onClick={() => simular(p.id)}>
          Simular
        </Button>
      ) : null}
      {podeAlvo ? (
        <Button
          variant="ghost"
          size="sm"
          aria-label={`Mudar alvo de ${p.nome}`}
          onClick={() => setAlvoDe({ produto: p.id })}
        >
          Mudar alvo
        </Button>
      ) : null}
    </span>
  );
  const dinheiro = (centavos: number | null) => (
    <span className="f4-num">{centavos === null ? "–" : formatBRL(centavos)}</span>
  );

  const produto: Column<LucroDoProduto> = {
    key: "produto",
    header: "Produto",
    cell: (p) => (
      <>
        {nome(p)}
        <small className="cdp-nota">{categoriaDe(p)}</small>
        {p.maisPesa ? <small className="cdp-nota cdp-pesa-aqui">Mais pesa: {p.maisPesa.nome}</small> : null}
      </>
    ),
  };
  const preco: Column<LucroDoProduto> = {
    key: "preco",
    header: "Preço",
    align: "end",
    cell: (p) => dinheiro(p.precoCentavos),
  };
  const colunas: Column<LucroDoProduto>[] =
    grupo === "sem-custo"
      ? [produto, preco, { key: "porque", header: "O que falta", cell: (p) => PORQUE[p.situacao] }]
      : [
          produto,
          preco,
          { key: "custo", header: "Custo", align: "end", cell: (p) => dinheiro(p.custoCentavos) },
          { key: "lucro", header: "Lucro por venda", align: "end", cell: sobra },
          { key: "alvo", header: "Alvo", align: "end", cell: alvo },
          {
            key: "pesa",
            header: "O que mais pesa",
            className: "cdp-pesa",
            cell: (p) =>
              p.maisPesa ? (
                <>
                  {p.maisPesa.nome}
                  <small className="cdp-nota f4-num">{formatBRL(p.maisPesa.centavos)}</small>
                </>
              ) : (
                "–"
              ),
          },
          ...(podeAlvo || podeSimular
            ? [
                {
                  key: "acoes",
                  header: <span className="f4-visually-hidden">Ações</span>,
                  align: "end",
                  className: "cdp-botoes",
                  cell: acoes,
                } satisfies Column<LucroDoProduto>,
              ]
            : []),
        ];
  const paginas =
    linhas.length > POR_PAGINA ? (
      <Pagination page={atual} pageSize={POR_PAGINA} total={linhas.length} onPageChange={setPagina} />
    ) : undefined;

  return (
    <>
      <div className="cdp-resposta">
        <div>
          <h2>{fraseDoLucro(produtos)}</h2>
          <p>
            {semNumero
              ? "Complete a ficha técnica e registre as compras dos insumos para o sistema saber o custo."
              : `Preço e custo desta unidade, sem promoção. A casa espera que sobrem ${porcento(painel.alvoDaCasa)} do preço.`}
          </p>
        </div>
        <span className="cdp-acoes">
          {podeAlvo ? (
            <Button variant="secondary" onClick={() => setAlvoDe({ produto: null })}>
              Lucro esperado
            </Button>
          ) : null}
          {podeSimular && !semNumero ? <Button onClick={() => simular(null)}>Simular preço</Button> : null}
        </span>
      </div>

      {aplicados > 0 ? (
        <Notice tone="info">
          {aplicados === 1 ? "Pronto: 1 preço mudou no cardápio." : `Pronto: ${aplicados} preços mudaram no cardápio.`}
        </Notice>
      ) : null}

      <fieldset className="cdp-chips" aria-label="Quais produtos">
        {GRUPOS.map(([chave, rotulo]) => (
          <Chip
            key={chave}
            count={doGrupo(produtos, chave).length}
            selected={grupo === chave}
            onClick={() => {
              setEscolhido(chave);
              setPagina(1);
            }}
          >
            {rotulo}
          </Chip>
        ))}
      </fieldset>

      {linhas.length === 0 ? (
        <p className="cdp-nota">{VAZIO[grupo]}</p>
      ) : celular ? (
        <>
          <ul className="cdp-lista" aria-label="Lucro por produto">
            {naPagina.map((p) => (
              <li key={p.id} className="cdp-linha">
                <div className="cdp-topo">
                  <span>
                    {nome(p)}
                    <small>{categoriaDe(p)}</small>
                  </span>
                  {grupo === "sem-custo" ? dinheiro(p.precoCentavos) : <span className="cdp-sobra">{sobra(p)}</span>}
                </div>
                {grupo === "sem-custo" ? (
                  <small className="cdp-nota">{PORQUE[p.situacao]}</small>
                ) : (
                  <div>
                    <small className="cdp-nota">
                      {`Custa ${formatBRL(p.custoCentavos ?? 0)}, vende a ${formatBRL(p.precoCentavos)}. Alvo ${porcento(p.alvo.percentual)}, ${origemDoAlvo(p.alvo, categorias)}.`}
                      {p.maisPesa ? ` Mais pesa: ${p.maisPesa.nome} (${formatBRL(p.maisPesa.centavos)}).` : ""}
                    </small>
                    {podeAlvo || podeSimular ? acoes(p) : null}
                  </div>
                )}
              </li>
            ))}
          </ul>
          {paginas}
        </>
      ) : (
        <DataTable
          caption="Lucro por produto"
          columns={colunas}
          rows={naPagina}
          rowKey={(p) => p.id}
          tall
          footer={paginas}
        />
      )}

      {simulando ? (
        <Simulador
          painel={painel}
          produto={produtos.find((p) => p.id === simulando.produto) ?? null}
          onFechar={() => setSimulando(null)}
          onAplicado={(alterados) => {
            setAplicados(alterados);
            setSimulando(null);
          }}
        />
      ) : null}
      {alvoDe ? (
        <JanelaDoAlvo
          painel={painel}
          produto={produtos.find((p) => p.id === alvoDe.produto) ?? null}
          onFechar={() => setAlvoDe(null)}
        />
      ) : null}
    </>
  );
}
