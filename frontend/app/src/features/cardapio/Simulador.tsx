import {
  BottomSheet,
  Button,
  Checkbox,
  MoneyField,
  Notice,
  Pagination,
  Select,
  Skeleton,
  TextField,
} from "@flow4tech/design-system";
import { type ReactNode, useState } from "react";
import { gravar } from "../cozinha/dados";
import { OrigemDoNumero } from "../relatorios/OrigemDoNumero";
import { usePermissoes } from "../sessao/permissoes";
import { AplicarPrecos, DePara, reais } from "./AplicarPrecos";
import { OpcoesDeCategoria } from "./comum";
import { gravarOpcao, type LucroDoProduto, lerOpcao, type PainelDoLucro, porcento } from "./lucro";
import {
  CHAVE_DA_TERMINACAO,
  fraseDaSimulacao,
  fraseDoRisco,
  lerAumento,
  MAXIMO_POR_VEZ,
  mudou,
  type PedidoDeSimulacao,
  type ProdutoSimulado,
  type Simulacao,
  TERMINACOES,
  useSimulacao,
} from "./simulacao";
import "../estoque/estoque.css";

const ABAIXO = "abaixo";
const ESCOLHER = "escolher";
const POR_PAGINA = 10;

const parte = (pontosBase: number | string | null) => (pontosBase === null ? "–" : porcento(Number(pontosBase) / 100));

/** What each product becomes: price, what is left of a sale and, when it sold, the profit of the period. */
function Linha({ produto: p }: { produto: ProdutoSimulado }) {
  const [antes, depois] = [p.margemAntesPercentual, p.margemDepoisPercentual];
  const sobra = depois === null ? null : antes === null ? porcento(Number(depois)) : null;
  return (
    <li className="cdp-linha">
      <div className="cdp-topo">
        <span>{p.nome}</span>
        <DePara de={reais(p.precoAntesCentavos)} para={reais(p.precoDepoisCentavos)} />
      </div>
      <small className="cdp-nota">
        {depois === null ? (
          "Sem custo completo: não dá para saber o lucro."
        ) : (
          <>
            Sobra do preço: {sobra ?? <DePara de={porcento(Number(antes))} para={porcento(Number(depois))} />} (alvo{" "}
            {porcento(Number(p.alvoPercentual))})
          </>
        )}
      </small>
      {depois === null ? null : (
        <small className="cdp-nota">
          {p.efeito ? (
            <>
              {`${Number(p.quantidade).toLocaleString("pt-BR")} vendidos. Lucro: `}
              <DePara de={reais(p.efeito.antes.lucroCentavos)} para={reais(p.efeito.depois.lucroCentavos)} />
            </>
          ) : (
            "Sem venda no período."
          )}
        </small>
      )}
    </li>
  );
}

function Resultado({ simulacao, modo }: { simulacao: Simulacao; modo: string }) {
  const [pagina, setPagina] = useState(1);
  const { produtos, total } = simulacao;
  const mudam = produtos.filter(mudou);
  const ficam = produtos.length - mudam.length;
  const atual = Math.min(pagina, Math.max(1, Math.ceil(mudam.length / POR_PAGINA)));
  const risco = fraseDoRisco(simulacao);
  const comparar: [string, ReactNode][] = total
    ? [
        [
          "Vendas",
          <DePara key="v" de={reais(total.antes.receitaCentavos)} para={reais(total.depois.receitaCentavos)} />,
        ],
        [
          "Custo sobre a venda",
          <DePara key="c" de={parte(total.antes.cmvPontosBase)} para={parte(total.depois.cmvPontosBase)} />,
        ],
        ["Lucro", <DePara key="l" de={reais(total.antes.lucroCentavos)} para={reais(total.depois.lucroCentavos)} />],
      ]
    : [];

  return (
    <>
      <h3>{fraseDaSimulacao(simulacao)}</h3>
      {mudam.length > 0 && total ? (
        <>
          {risco ? <p>{risco}</p> : null}
          <dl className="f4-kv">
            {comparar.map(([nome, valor]) => (
              <div key={nome} style={{ display: "contents" }}>
                <dt>{nome}</dt>
                <dd>{valor}</dd>
              </div>
            ))}
          </dl>
          <small className="cdp-nota">
            As mesmas vendas do período, com o preço e o custo de hoje. O lucro não desconta as despesas da casa.
          </small>
        </>
      ) : null}
      <OrigemDoNumero atual={simulacao.origem} />
      {mudam.length > 0 ? (
        <ul className="cdp-lista" aria-label="Preços simulados">
          {mudam.slice((atual - 1) * POR_PAGINA, atual * POR_PAGINA).map((p) => (
            <Linha key={p.produtoId} produto={p} />
          ))}
        </ul>
      ) : null}
      {mudam.length > POR_PAGINA ? (
        <Pagination page={atual} pageSize={POR_PAGINA} total={mudam.length} onPageChange={setPagina} />
      ) : null}
      {ficam > 0 ? (
        <small className="cdp-nota">
          {ficam === 1 ? "1 produto fica com o preço de hoje" : `${ficam} produtos ficam com o preço de hoje`}
          {modo === "alvo" ? ": já no alvo ou sem custo completo." : "."}
        </small>
      ) : null}
    </>
  );
}

interface Props {
  painel: PainelDoLucro;
  /** Opened on one product; null = from the list. */
  produto: LucroDoProduto | null;
  onFechar: () => void;
  onAplicado: (alterados: number) => void;
}

/** "What if I charge more?": which products, what to do to the price, and the answer right below. No price changes before the review of {@link AplicarPrecos}. */
export function Simulador({ painel, produto, onFechar, onAplicado }: Props) {
  const abaixo = painel.produtos.filter((p) => p.situacao === "abaixo").map((p) => p.id);
  const porNome = [...painel.produtos].sort((a, b) => a.nome.localeCompare(b.nome, "pt-BR"));
  const permissoes = usePermissoes();
  const podeConfigurar = permissoes.pode("organizacao:configurar");
  const podeAplicar = permissoes.pode("produto:gerenciar") && permissoes.pode("cardapio:preco-alterar");
  const [aplicando, setAplicando] = useState<ProdutoSimulado[] | null>(null);
  const [escolha, setQuais] = useState(abaixo.length > 0 ? ABAIXO : ESCOLHER);
  const [marcados, setMarcados] = useState<string[]>([]);
  // A product already at its target has nothing to reach: it opens on the question a person would ask.
  const [modo, setModo] = useState(
    produto && produto.situacao !== "abaixo" ? "percentual" : abaixo.length > 0 ? "alvo" : "percentual",
  );
  const [aumento, setAumento] = useState("5");
  const [preco, setPreco] = useState("");
  const [queda, setQueda] = useState("");
  const [dias, setDias] = useState("30");
  const [terminacao, setTerminacao] = useState<string | null>(null);
  const [padrao, setPadrao] = useState<{ salvando?: boolean; feito?: string; falha?: string }>({});
  // The list can empty while the sheet is open, after somebody else changes the prices.
  const quais = escolha === ABAIXO && abaixo.length === 0 ? ESCOLHER : escolha;

  const ids = produto ? [produto.id] : quais === ABAIXO ? abaixo : quais === ESCOLHER ? marcados : null;
  const percentual = lerAumento(aumento);
  const perda = queda.trim() === "" ? 0 : lerAumento(queda, 0);
  const falta =
    ids?.length === 0
      ? "Marque os produtos para ver o resultado."
      : modo === "percentual" && percentual === null
        ? "Diga quanto subir para ver o resultado."
        : modo === "preco" && Number(preco) === 0
          ? "Digite o preço novo para ver o resultado."
          : perda === null
            ? "Corrija a queda nas vendas para ver o resultado."
            : null;
  const pedido: PedidoDeSimulacao | null = falta
    ? null
    : {
        produtoIds: ids,
        categoriaId: ids ? null : quais,
        modo,
        percentual: modo === "percentual" ? percentual : null,
        precoCentavos: modo === "preco" ? Number(preco) : null,
        terminacao,
        quedaPercentual: perda,
        dias: Number(dias),
      };
  const simulacao = useSimulacao(pedido);
  const daCasa = simulacao.data?.terminacaoDaCasa;
  const mudam = falta || simulacao.isError ? [] : (simulacao.data?.produtos.filter(mudou) ?? []);
  const demais = mudam.length > MAXIMO_POR_VEZ;

  async function usarSempre(valor: string) {
    setPadrao({ salvando: true });
    const falha = await gravar(async () => gravarOpcao(await lerOpcao(CHAVE_DA_TERMINACAO), valor), {
      travada: "A organização travou este valor para as unidades.",
    });
    setPadrao(falha === null ? { feito: valor } : { falha });
  }

  if (aplicando) {
    return <AplicarPrecos produtos={aplicando} onVoltar={() => setAplicando(null)} onAplicado={onAplicado} />;
  }

  return (
    <BottomSheet
      open
      onOpenChange={(continua) => !continua && onFechar()}
      title={produto ? `Simular preço de ${produto.nome}` : "Simular preço"}
      description={
        podeAplicar
          ? "Nenhum preço do cardápio muda antes de você aplicar."
          : "É só uma simulação: nenhum preço do cardápio muda."
      }
      size="lg"
      closeButton
      footer={
        podeAplicar ? (
          <Button
            disabled={mudam.length === 0 || demais || simulacao.atrasada || simulacao.isFetching}
            onClick={() => setAplicando(mudam)}
          >
            Aplicar preços
          </Button>
        ) : undefined
      }
    >
      <div className="cdp-simulador">
        <div className="cdp-campos">
          {produto ? null : (
            <Select label="Quais produtos" value={quais} onChange={(e) => setQuais(e.target.value)}>
              {abaixo.length > 0 ? <option value={ABAIXO}>{`Abaixo do alvo (${abaixo.length})`}</option> : null}
              <option value={ESCOLHER}>Escolher produtos</option>
              <OpcoesDeCategoria categorias={painel.categorias} tudo />
            </Select>
          )}
          <Select label="O que fazer" value={modo} onChange={(e) => setModo(e.target.value)}>
            <option value="alvo">Chegar ao lucro esperado</option>
            <option value="percentual">Subir um percentual</option>
            <option value="preco">Usar um preço novo</option>
          </Select>
          {modo === "percentual" ? (
            <TextField
              label="Subir quanto (%)"
              inputMode="decimal"
              autoComplete="off"
              maxLength={6}
              value={aumento}
              onChange={(e) => setAumento(e.target.value)}
              error={aumento !== "" && percentual === null ? "Use um número até 100." : undefined}
            />
          ) : null}
          {modo === "preco" ? <MoneyField label="Preço novo" digits={preco} onDigitsChange={setPreco} /> : null}
        </div>
        {!produto && quais === ESCOLHER ? (
          <fieldset className="cdp-escolha" aria-label="Produtos da simulação">
            {porNome.map((p) => (
              <Checkbox
                key={p.id}
                label={p.nome}
                checked={marcados.includes(p.id)}
                onChange={(e) =>
                  setMarcados(e.target.checked ? [...marcados, p.id] : marcados.filter((id) => id !== p.id))
                }
              />
            ))}
          </fieldset>
        ) : null}
        <details className="est-mais">
          <summary>Mais opções</summary>
          <div className="cdp-campos">
            <TextField
              label="Queda nas vendas (%)"
              hint="Quanto você acha que vai deixar de vender."
              inputMode="decimal"
              autoComplete="off"
              maxLength={6}
              placeholder="0"
              value={queda}
              onChange={(e) => setQueda(e.target.value)}
              error={perda === null ? "Use um número de 0 a 100." : undefined}
            />
            <Select label="Vendas de" value={dias} onChange={(e) => setDias(e.target.value)}>
              {[7, 30, 60, 90].map((n) => (
                <option key={n} value={n}>{`Últimos ${n} dias`}</option>
              ))}
            </Select>
            {modo === "preco" ? null : (
              <Select
                label="Preço termina em"
                value={terminacao ?? daCasa ?? "90"}
                onChange={(e) => {
                  setTerminacao(e.target.value);
                  setPadrao({});
                }}
              >
                {TERMINACOES.map(([valor, nome]) => (
                  <option key={valor} value={valor}>
                    {nome}
                  </option>
                ))}
              </Select>
            )}
          </div>
          {podeConfigurar && modo !== "preco" && terminacao !== null && daCasa && terminacao !== daCasa ? (
            padrao.feito === terminacao ? (
              <p className="cdp-nota" role="status">
                Pronto: as próximas simulações já abrem assim.
              </p>
            ) : (
              <Button
                variant="ghost"
                size="sm"
                loading={padrao.salvando === true}
                onClick={() => void usarSempre(terminacao)}
              >
                Usar sempre esta terminação
              </Button>
            )
          ) : null}
          {padrao.falha ? (
            <p role="alert" className="f4-field-error">
              {padrao.falha}
            </p>
          ) : null}
        </details>
        <section className="cdp-resultado" aria-label="Resultado da simulação" aria-busy={simulacao.atrasada}>
          {falta ? (
            <p className="cdp-nota">{falta}</p>
          ) : simulacao.isError ? (
            <Notice
              tone="error"
              action={
                <Button variant="secondary" onClick={() => void simulacao.refetch()}>
                  Tentar novamente
                </Button>
              }
            >
              Não foi possível simular agora.
            </Notice>
          ) : simulacao.data ? (
            <>
              <p className="cdp-nota" role="status">
                {simulacao.atrasada ? "Calculando de novo…" : "Resultado"}
              </p>
              <Resultado simulacao={simulacao.data} modo={modo} />
              {podeAplicar && demais ? (
                <p className="cdp-nota">{`Dá para aplicar até ${MAXIMO_POR_VEZ} produtos por vez. Escolha uma categoria ou menos produtos.`}</p>
              ) : null}
            </>
          ) : (
            <Skeleton rows={4} label="Calculando a simulação" />
          )}
        </section>
      </div>
    </BottomSheet>
  );
}
