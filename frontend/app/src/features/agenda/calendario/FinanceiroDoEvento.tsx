import {
  Button,
  formatBRL,
  Icon,
  MoneyField,
  Notice,
  SegmentedControl,
  Select,
  Skeleton,
  TextField,
} from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { type FormEvent, useEffect, useId, useRef, useState } from "react";
import { useProdutos } from "../../comandas/cardapio";
import { ContaDoCusto, SituacaoDaContaDoCusto } from "./ContaDoCusto";
import "./financeiro.css";
import {
  CUSTOS_MAXIMO,
  type CustoNaTela,
  carregarFinanceiro,
  corpoDoFinanceiro,
  custoNovo,
  type ErrosDosCustos,
  errosDosCustos,
  type Financeiro,
  type FormularioDoFinanceiro,
  formularioDoFinanceiro,
  oQueFalta,
  type RespostaDoFinanceiro,
  salvarFinanceiro,
  salvoComoEsta,
  tiposOferecidos,
  totais,
  voltarParaASerie,
} from "./financeiro";
import { ResultadoDoEvento } from "./ResultadoDoEvento";

/** What the footer of the sheet offers: nothing to save, a form to save, or a save on its way. */
export type EstadoDoFinanceiro = "nada" | "pronto" | "enviando";

interface Props {
  itemId: string;
  /** The original date of the occurrence when the event repeats; null for a plain event. */
  data: string | null;
  /** The day the event happens. */
  dia: string;
  editar: boolean;
  verProdutos: boolean;
  /** The person may turn a cost into a bill to pay. */
  gerarConta: boolean;
  /** The id of the form, so the button in the footer of the sheet submits it. */
  formId: string;
  onEstado: (estado: EstadoDoFinanceiro) => void;
}

const reais = (valor: number | string | null | undefined): string | null =>
  valor === null || valor === undefined ? null : formatBRL(Number(valor));

/** The money of one event (F4-0361): act, costs and cover charge. A repeating event has one set of values for every date, and any date may have its own. */
export default function FinanceiroDoEvento({
  itemId,
  data,
  dia,
  editar,
  verProdutos,
  gerarConta,
  formId,
  onEstado,
}: Props) {
  const [alcance, setAlcance] = useState<"data" | "serie">("data");
  const [vez, setVez] = useState(0);
  const [salvo, setSalvo] = useState<string | null>(null);
  const alvo = alcance === "data" ? data : null;
  // Read once per opening: a refetch in the background would change the version under what the person is typing.
  const consulta = useQuery({
    queryKey: ["evento-financeiro", itemId, alvo, vez],
    queryFn: () => carregarFinanceiro(itemId, alvo),
    gcTime: 0,
    staleTime: Number.POSITIVE_INFINITY,
  });
  const f = consulta.data;
  const temFormulario = editar && f !== undefined && f.motivo === null;

  useEffect(() => {
    onEstado(temFormulario ? "pronto" : "nada");
    return () => onEstado("nada");
  }, [temFormulario, onEstado]);

  const reler = (texto: string | null) => {
    setSalvo(texto);
    setVez((v) => v + 1);
  };

  return (
    <div className="cal-fin">
      {data !== null ? (
        <SegmentedControl
          label="Valores de"
          options={[
            { value: "data", label: "Só esta data" },
            { value: "serie", label: "Todas as datas" },
          ]}
          value={alcance}
          onChange={(novo) => {
            setAlcance(novo);
            setSalvo(null);
          }}
        />
      ) : null}
      {data === null || alvo !== null ? (
        <ResultadoDoEvento itemId={itemId} data={alvo} dia={dia} editar={editar} vez={vez} />
      ) : null}
      {salvo ? <Notice tone="info">{salvo}</Notice> : null}
      {consulta.isPending ? <Skeleton rows={4} label="Carregando os custos" /> : null}
      {consulta.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" size="sm" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar os custos do evento.
        </Notice>
      ) : null}
      {f?.motivo ? <Notice tone="info">{oQueFalta(f.motivo)}</Notice> : null}
      {f && f.motivo === null ? (
        editar ? (
          <Formulario
            key={`${alcance}-${vez}`}
            f={f}
            data={alvo}
            dia={dia}
            gerarConta={gerarConta}
            serie={data !== null && alvo === null}
            formId={formId}
            verProdutos={verProdutos}
            onEstado={onEstado}
            onReler={reler}
          />
        ) : (
          <Leitura f={f} />
        )
      ) : null}
    </div>
  );
}

function Leitura({ f }: { f: Financeiro }) {
  if (f.origem === "nenhuma") {
    return <p className="cal-nota">Nenhum valor informado para este evento.</p>;
  }

  const linhas: [string, string | null | undefined][] = [
    ["Atração", f.atracao],
    ["Tipo", f.tipo],
    ["Couvert por pessoa", reais(f.couvertCentavos)],
    ["Couvert no cardápio", f.produtoNome],
    ["Consumação mínima", reais(f.consumacaoMinimaCentavos)],
  ];
  return (
    <>
      <dl className="cal-ficha">
        {linhas.map(([nome, valor]) =>
          valor ? (
            <div key={nome}>
              <dt>{nome}</dt>
              <dd>{valor}</dd>
            </div>
          ) : null,
        )}
        {f.custos.map((c) => (
          <div key={c.id}>
            <dt>{c.descricao}</dt>
            <dd>
              {[
                c.previstoCentavos === null ? null : `Previsto ${reais(c.previstoCentavos)}`,
                c.realCentavos === null ? null : `Real ${reais(c.realCentavos)}`,
              ]
                .filter(Boolean)
                .join(" · ")}
              <SituacaoDaContaDoCusto custo={c} />
            </dd>
          </div>
        ))}
      </dl>
      <Totais previsto={Number(f.previstoCentavos)} real={f.realCentavos === null ? null : Number(f.realCentavos)} />
    </>
  );
}

function Totais({ previsto, real }: { previsto: number; real: number | null }) {
  return (
    <p className="cal-fin-total">
      <span>
        Previsto <strong>{formatBRL(previsto)}</strong>
      </span>
      {real === null ? null : (
        <span>
          Real <strong>{formatBRL(real)}</strong>
        </span>
      )}
    </p>
  );
}

interface FormularioProps {
  f: Financeiro;
  data: string | null;
  dia: string;
  gerarConta: boolean;
  /** The values of every date: what was really spent belongs to one date, so it is not asked here. */
  serie: boolean;
  formId: string;
  verProdutos: boolean;
  onEstado: (estado: EstadoDoFinanceiro) => void;
  onReler: (texto: string | null) => void;
}

function Formulario({ f, data, dia, gerarConta, serie, formId, verProdutos, onEstado, onReler }: FormularioProps) {
  const id = useId();
  const formulario = useRef<HTMLFormElement>(null);
  const [form, setForm] = useState<FormularioDoFinanceiro>(() => formularioDoFinanceiro(f));
  const [erros, setErros] = useState<ErrosDosCustos>({});
  const [tentativa, setTentativa] = useState(0);
  const [enviando, setEnviando] = useState(false);
  const [falha, setFalha] = useState<{ mensagem: string; desatualizado: boolean } | null>(null);
  const produtos = useProdutos(verProdutos);
  // Generating a bill changes no value of the event, so it only refreshes this: what is being typed stays.
  const [gravados, setGravados] = useState(f.custos);
  const versao = Number(f.versao);
  const total = totais(form.custos);

  const mudar = (parte: Partial<FormularioDoFinanceiro>) => setForm((antes) => ({ ...antes, ...parte }));
  const mudarCusto = (chave: string, parte: Partial<CustoNaTela>) =>
    mudar({ custos: form.custos.map((c) => (c.chave === chave ? { ...c, ...parte } : c)) });

  // After a refused submit the first invalid field takes the focus, which also scrolls it into view.
  useEffect(() => {
    if (tentativa > 0) {
      formulario.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
    }
  }, [tentativa]);

  async function enviar(chamada: () => Promise<RespostaDoFinanceiro>, texto: string) {
    setEnviando(true);
    onEstado("enviando");
    setFalha(null);
    const resposta = await chamada();
    setEnviando(false);
    onEstado("pronto");
    if (resposta.ok) {
      onReler(texto);
    } else {
      setFalha(resposta);
    }
  }

  function salvar(evento: FormEvent) {
    evento.preventDefault();
    if (enviando) {
      return;
    }

    const achados = errosDosCustos(form.custos);
    setErros(achados);
    if (Object.keys(achados).length > 0) {
      setTentativa((t) => t + 1);
      return;
    }

    void enviar(
      () => salvarFinanceiro(f.itemId, corpoDoFinanceiro(form, data, versao)),
      serie ? "Valores salvos para todas as datas." : data ? "Valores salvos só para esta data." : "Valores salvos.",
    );
  }

  /** The price of the chosen product is what the guest pays: it fills the amount nobody typed yet. */
  function escolherProduto(produtoId: string) {
    const preco = produtos.data?.find((p) => p.id === produtoId)?.precoCentavos;
    mudar({ produtoId, ...(form.couvert === "" && preco !== undefined ? { couvert: String(preco) } : {}) });
  }

  return (
    <form ref={formulario} id={formId} className="cal-form" onSubmit={salvar} noValidate>
      {serie ? (
        <p className="cal-nota">
          Valem para as datas sem valores próprios, inclusive as que já passaram. O valor real e a conta a pagar são de
          cada data.
        </p>
      ) : null}
      {data !== null && f.origem === "serie" ? (
        <p className="cal-nota">Esta data usa os valores de todas as datas. Ao salvar, ela passa a ter os seus.</p>
      ) : null}
      {data !== null && f.origem === "data" ? (
        <Notice
          tone="info"
          action={
            <Button
              variant="secondary"
              size="sm"
              disabled={enviando}
              onClick={() =>
                void enviar(
                  () => voltarParaASerie(f.itemId, data, versao),
                  "Esta data voltou a usar os valores de todas.",
                )
              }
            >
              Usar os de todas as datas
            </Button>
          }
        >
          Esta data tem valores próprios.
        </Notice>
      ) : null}
      <fieldset disabled={enviando}>
        <div className="cal-fin-par">
          <TextField
            label="Atração"
            list={`${id}-atracoes`}
            autoComplete="off"
            maxLength={80}
            value={form.atracao}
            onChange={(e) => mudar({ atracao: e.target.value })}
          />
          <TextField
            label="Tipo"
            list={`${id}-tipos`}
            autoComplete="off"
            maxLength={40}
            value={form.tipo}
            onChange={(e) => mudar({ tipo: e.target.value })}
          />
        </div>
        <datalist id={`${id}-atracoes`}>
          {f.atracoesUsadas.map((a) => (
            <option key={a} value={a} />
          ))}
        </datalist>
        <datalist id={`${id}-tipos`}>
          {tiposOferecidos(f.tiposUsados).map((t) => (
            <option key={t} value={t} />
          ))}
        </datalist>
        <h3 className="cal-fin-titulo">Custos</h3>
        {form.custos.map((c, i) => {
          const gravado = serie ? undefined : gravados.find((g) => g.id === c.id);
          return (
            <fieldset key={c.chave} className="cal-fin-custo">
              <legend className="f4-visually-hidden">{c.descricao.trim() || `Custo ${i + 1}`}</legend>
              <TextField
                label="Descrição"
                autoComplete="off"
                maxLength={80}
                value={c.descricao}
                error={erros[c.chave]?.descricao}
                onChange={(e) => mudarCusto(c.chave, { descricao: e.target.value })}
              />
              <MoneyField
                label={serie ? "Valor" : "Previsto"}
                digits={c.previsto}
                error={erros[c.chave]?.valor}
                onDigitsChange={(previsto) => mudarCusto(c.chave, { previsto })}
              />
              {serie ? null : (
                <MoneyField label="Real" digits={c.real} onDigitsChange={(real) => mudarCusto(c.chave, { real })} />
              )}
              {gravado?.contaGerada ? null : (
                <Button
                  variant="ghost"
                  iconOnly
                  className="cal-fin-remover"
                  aria-label={`Remover ${c.descricao.trim() || `custo ${i + 1}`}`}
                  onClick={() => mudar({ custos: form.custos.filter((x) => x.chave !== c.chave) })}
                >
                  <Icon name="x" />
                </Button>
              )}
              {gravado ? (
                <ContaDoCusto
                  itemId={f.itemId}
                  data={data}
                  dia={dia}
                  custo={gravado}
                  mudou={!salvoComoEsta(c, gravado)}
                  podeGerar={gerarConta}
                  onGerada={(novo) => setGravados(novo.custos)}
                  onReler={() => onReler(null)}
                />
              ) : null}
            </fieldset>
          );
        })}
        {form.custos.length < CUSTOS_MAXIMO ? (
          <Button variant="secondary" onClick={() => mudar({ custos: [...form.custos, custoNovo()] })}>
            Adicionar custo
          </Button>
        ) : null}
        <Totais {...total} />
        <MoneyField
          label="Couvert por pessoa"
          hint="Deixe vazio se a entrada é livre."
          digits={form.couvert}
          onDigitsChange={(couvert) => mudar({ couvert })}
        />
        <details className="cal-fin-mais" open={form.produtoId !== "" || form.consumacao !== "" || undefined}>
          <summary>Mais opções</summary>
          <div className="cal-fin-opcoes">
            {verProdutos ? (
              <Select
                label="Couvert no cardápio"
                hint="O produto lançado na comanda para cobrar o couvert."
                value={form.produtoId}
                onChange={(e) => escolherProduto(e.target.value)}
              >
                <option value="">Nenhum</option>
                {form.produtoId !== "" && !produtos.data?.some((p) => p.id === form.produtoId) ? (
                  <option value={form.produtoId}>{f.produtoNome ?? "Produto atual"}</option>
                ) : null}
                {(produtos.data ?? []).map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.nome}
                  </option>
                ))}
              </Select>
            ) : null}
            <MoneyField
              label="Consumação mínima"
              hint="Só para consulta: não é cobrada na comanda."
              digits={form.consumacao}
              onDigitsChange={(consumacao) => mudar({ consumacao })}
            />
          </div>
        </details>
      </fieldset>
      {falha ? (
        <Notice
          tone="error"
          {...(falha.desatualizado
            ? {
                action: (
                  <Button variant="secondary" size="sm" onClick={() => onReler(null)}>
                    Ver os valores atuais
                  </Button>
                ),
              }
            : {})}
        >
          {falha.mensagem}
        </Notice>
      ) : null}
    </form>
  );
}
