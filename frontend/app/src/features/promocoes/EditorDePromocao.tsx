import {
  BottomSheet,
  Button,
  Checkbox,
  formatBRL,
  MoneyField,
  Notice,
  Radio,
  RadioCard,
  Select,
  Switch,
  TextField,
} from "@flow4tech/design-system";
import { type ReactNode, useEffect, useId, useRef, useState } from "react";
import { api } from "../sessao/sessao";
import { enviar } from "./dados";
import {
  atravessaMeiaNoite,
  conflitos,
  corpoDeAlteracao,
  corpoDeCriacao,
  DIAS_DA_SEMANA,
  type Erros,
  escolhidos,
  type Formulario,
  formularioDaRegra,
  formularioNovo,
  lerPercentual,
  nomesEntreAspas,
  precoComDesconto,
  precoDeTabela,
  type Regra,
  regraDoFormulario,
  type Tipo,
  textoDaOferta,
  textoDeQuando,
  textoDoPercentual,
  validar,
} from "./logica";
import { type Cardapio, ProdutosDaRegra, SeletorDeProdutos } from "./SeletorDeProdutos";

function soDoCardapio(form: Formulario, produtos: Cardapio["produtos"]): Formulario {
  if (produtos === undefined) {
    return form;
  }

  const existentes = new Set(produtos.map((p) => p.id));
  return {
    ...form,
    quantidades: Object.fromEntries(Object.entries(form.quantidades).filter(([id]) => existentes.has(id))),
  };
}

interface Props {
  tipo: Tipo;
  /** The rule being edited, as it was when the editor opened; null creates one. */
  regra: Regra | null;
  regras: readonly Regra[];
  cardapio: Cardapio;
  unidade: string | undefined;
  agora: Date;
  onFechar: () => void;
  onSalva: (nome: string, tipo: Tipo, nova: boolean) => void;
  /** The rule is gone (another unit, or no longer there): close and say it on the page. */
  onSumiu: (mensagem: string) => void;
  /** Reads the list again and answers it; undefined when it could not be read. */
  recarregarRegras: () => Promise<readonly Regra[] | undefined>;
}

const ErroDoGrupo = ({ texto }: { texto: string | undefined }) =>
  texto ? (
    <p role="alert" className="f4-field-error">
      {texto}
    </p>
  ) : null;

/** One subject of the form under its name (prototype `.pm-fs`). */
function Grupo({ nome, children }: { nome: string; children: ReactNode }) {
  return (
    <fieldset className="pm-grupo">
      <legend className="f4-field-label">{nome}</legend>
      {children}
    </fieldset>
  );
}

const ATALHOS = [
  ["Todos os dias", [0, 1, 2, 3, 4, 5, 6]],
  ["Seg a sex", [1, 2, 3, 4, 5]],
  ["Sáb e dom", [0, 6]],
] as const;

/** When the rule holds: one off or repeating, its days, its dates and its hours. */
function Quando({
  form,
  erros,
  mudar,
  comUltima,
  onComUltima,
}: {
  form: Formulario;
  erros: Erros;
  mudar: (parte: Partial<Formulario>) => void;
  /** The second date is asked for: a one-off rule from one day to another, a recurring one that ends. */
  comUltima: boolean;
  onComUltima: (com: boolean) => void;
}) {
  const id = useId();
  const pontual = form.quando === "pontual";
  const escolherModo = (quando: Formulario["quando"]) => {
    onComUltima(form.ultimo !== "");
    mudar({ quando });
  };
  const semUltima = () => {
    onComUltima(false);
    mudar({ ultimo: "" });
  };
  const ultima = comUltima ? (
    <TextField
      label={pontual ? "Até" : "Última data"}
      type="date"
      value={form.ultimo}
      onChange={(e) => mudar({ ultimo: e.target.value })}
      error={erros.ultimo}
      hint={pontual ? "Em branco, vale um dia só." : undefined}
    />
  ) : null;
  return (
    <>
      <Grupo nome="Quando vale">
        <div className="pm-duas">
          <RadioCard
            name={`${id}-modo`}
            label="Pontual"
            description="Um dia ou um período, uma vez só."
            checked={pontual}
            onChange={() => escolherModo("pontual")}
          />
          <RadioCard
            name={`${id}-modo`}
            label="Recorrente"
            description="Repete nos dias da semana escolhidos."
            checked={!pontual}
            onChange={() => escolherModo("recorrente")}
          />
        </div>
      </Grupo>
      {pontual ? (
        <>
          <div className="pm-linha">
            <Radio name={`${id}-periodo`} label="Um dia específico" checked={!comUltima} onChange={semUltima} />
            <Radio
              name={`${id}-periodo`}
              label="De uma data até outra"
              checked={comUltima}
              onChange={() => onComUltima(true)}
            />
          </div>
          <div className="pm-campos">
            <TextField
              label={comUltima ? "De" : "Dia"}
              type="date"
              value={form.primeiro}
              onChange={(e) => mudar({ primeiro: e.target.value })}
              error={erros.primeiro}
            />
            {ultima}
          </div>
        </>
      ) : (
        <>
          <Grupo nome="Dias da semana">
            <div className="pm-linha">
              {DIAS_DA_SEMANA.map(({ dia, nome }) => (
                <Checkbox
                  key={dia}
                  className="pm-opcao"
                  label={nome.toLowerCase()}
                  checked={form.dias.includes(dia)}
                  onChange={(e) =>
                    mudar({ dias: e.target.checked ? [...form.dias, dia] : form.dias.filter((d) => d !== dia) })
                  }
                />
              ))}
            </div>
            <div className="pm-linha">
              {ATALHOS.map(([texto, dias]) => (
                <Button key={texto} variant="ghost" size="sm" onClick={() => mudar({ dias: [...dias] })}>
                  {texto}
                </Button>
              ))}
            </div>
            <ErroDoGrupo texto={erros.dias} />
          </Grupo>
          <div className="pm-campos">
            <TextField
              label="Começa em (opcional)"
              type="date"
              value={form.primeiro}
              onChange={(e) => mudar({ primeiro: e.target.value })}
              error={erros.primeiro}
            />
          </div>
          <Grupo nome="Termina">
            <div className="pm-linha">
              <Radio name={`${id}-fim`} label="Continua, sem data final" checked={!comUltima} onChange={semUltima} />
              <Radio
                name={`${id}-fim`}
                label="Termina em uma data"
                checked={comUltima}
                onChange={() => onComUltima(true)}
              />
            </div>
            {ultima ? <div className="pm-campos">{ultima}</div> : null}
          </Grupo>
        </>
      )}
      <Grupo nome="Horário">
        <div className="pm-linha">
          <Radio
            name={`${id}-horario`}
            label="O dia todo"
            checked={!form.comHorario}
            onChange={() => mudar({ comHorario: false })}
          />
          <Radio
            name={`${id}-horario`}
            label="Só em um horário"
            checked={form.comHorario}
            onChange={() => mudar({ comHorario: true })}
          />
        </div>
        {form.comHorario ? (
          <div className="pm-campos">
            <TextField
              label="Das"
              type="time"
              value={form.horaInicio}
              onChange={(e) => mudar({ horaInicio: e.target.value })}
              error={erros.horario}
            />
            <TextField
              label="Às"
              type="time"
              value={form.horaFim}
              onChange={(e) => mudar({ horaFim: e.target.value })}
              hint={
                atravessaMeiaNoite(form.horaInicio, form.horaFim) && form.horaInicio !== form.horaFim
                  ? "Termina no dia seguinte."
                  : undefined
              }
            />
          </div>
        ) : null}
      </Grupo>
    </>
  );
}

/** What is being offered, when and where, in three lines that follow the typing (prototype `.pm-sum`). */
function Resumo({
  form,
  previa,
  cardapio,
  unidade,
}: {
  form: Formulario;
  previa: Regra | null;
  cardapio: Cardapio;
  unidade: string | undefined;
}) {
  const produtos = escolhidos(form);
  const valor = Number(form.centavos);
  let oferta: ReactNode;
  if (form.tipo === "combo") {
    const tabela = precoDeTabela(produtos, cardapio.produtos ?? []) ?? 0;
    const economia = tabela - valor;
    oferta = (
      <>
        Combo por <b>{valor > 0 ? formatBRL(valor) : "…"}</b>
        {valor > 0 && tabela > 0
          ? ` (soma dos itens ${formatBRL(tabela)}${economia > 0 ? `, economiza ${formatBRL(economia)}` : ""})`
          : null}
      </>
    );
  } else {
    const percentual = form.tipo === "percentual" ? lerPercentual(form.percentual) : null;
    let desconto: string | null = null;
    if (percentual !== null) {
      desconto = textoDoPercentual(percentual);
    } else if (form.tipo === "valor" && valor > 0) {
      desconto = formatBRL(valor);
    }

    oferta = (
      <>
        <b>{desconto ?? "Desconto"}</b>
        {desconto === null ? null : form.tipo === "valor" ? " de desconto por unidade" : " de desconto"}
        {" em "}
        <b>{produtos.length}</b>
        {produtos.length === 1 ? " produto" : " produtos"}
      </>
    );
  }

  return (
    <div className="pm-resumo f4-num" aria-live="polite">
      <p>{oferta}</p>
      {previa ? <p>{textoDeQuando(previa)}</p> : null}
      <p>{form.todasAsUnidades ? "Todas as unidades" : `Só em ${unidade ?? "esta unidade"}`}</p>
    </div>
  );
}

/**
 * Create or change one rule (prototype `.pm-ed`): the phone sheet, a wide window from 500px, in two columns on the computer (the rule on the left, its products and the summary on the right).
 * A version conflict keeps what was typed.
 */
export function EditorDePromocao({
  tipo,
  regra,
  regras,
  cardapio,
  unidade,
  agora,
  onFechar,
  onSalva,
  onSumiu,
  recarregarRegras,
}: Props) {
  const formId = useId();
  const [base, setBase] = useState(regra);
  const [digitado, setForm] = useState<Formulario>(() => (regra ? formularioDaRegra(regra) : formularioNovo(tipo)));
  const [comUltima, setComUltima] = useState(digitado.ultimo !== "");
  /** What the last attempt to save pointed at and is still wrong. */
  const [marcados, setMarcados] = useState<Erros>({});
  const [falha, setFalha] = useState<string | undefined>();
  const [mudouFora, setMudouFora] = useState(false);
  const [enviando, setEnviando] = useState(false);

  const nova = base === null;
  // A product that left the menu since it was marked is no longer a choice: it could not be unmarked.
  const form = nova ? soDoCardapio(digitado, cardapio.produtos) : digitado;
  const combo = form.tipo === "combo";
  // A fixed value drops its message for good: it only comes back on the next attempt, never under the fingers of who is typing.
  const erros: Erros = Object.fromEntries(
    Object.entries(validar(form, nova, comUltima)).filter(([campo]) => campo in marcados),
  );
  const faltando = Object.keys(erros).length;
  if (faltando !== Object.keys(marcados).length) {
    setMarcados(erros);
  }

  // Saving from the end of a long form: the warning that the rule changed sits at the top, so it is brought into view.
  const aviso = useRef<HTMLDivElement>(null);
  const outraVersao = mudouFora ? base : null;
  useEffect(() => {
    if (outraVersao) {
      aviso.current?.scrollIntoView?.({ block: "center" });
    }
  }, [outraVersao]);
  const mudar = (parte: Partial<Formulario>) => setForm((atual) => ({ ...atual, ...parte }));
  const previa = regraDoFormulario(form, base);
  const disputa = previa ? conflitos(previa, regras, agora) : [];
  const precoNovo = (preco: number) => precoComDesconto(form, preco);

  async function salvar() {
    const achados = validar(form, nova, comUltima);
    setMarcados(achados);
    setFalha(undefined);
    if (Object.keys(achados).length > 0) {
      return;
    }

    setEnviando(true);
    const resposta = await enviar(() =>
      base === null
        ? api.POST("/promocoes", { body: corpoDeCriacao(form) })
        : api.PUT("/promocoes/{promocaoId}", {
            params: { path: { promocaoId: base.id } },
            body: corpoDeAlteracao(form, base),
          }),
    );
    if (resposta.ok) {
      onSalva(form.nome.trim(), form.tipo, nova);
      return;
    }

    if (base !== null && resposta.status === 409) {
      const lidas = await recarregarRegras();
      setEnviando(false);
      if (!lidas) {
        setFalha(
          "Esta regra foi alterada em outro aparelho e não deu para ler como ela está agora. Tente salvar de novo.",
        );
        return;
      }

      const atual = lidas.find((r) => r.id === base.id);
      if (atual) {
        // The next save carries the version just read: the person has seen how the rule is now.
        setBase(atual);
        setMudouFora(true);
      } else {
        onSumiu("Esta regra não está mais disponível nesta unidade.");
      }

      return;
    }

    setEnviando(false);
    if (resposta.status === 404) {
      onSumiu(resposta.mensagem);
      return;
    }

    if (resposta.status === 400) {
      cardapio.recarregar();
    }

    setFalha(resposta.mensagem);
  }

  const nomeDoTipo = combo ? "combo" : "promoção";
  const titulo = nova ? (combo ? "Novo combo" : "Nova promoção") : `Editar ${nomeDoTipo}`;
  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => {
        if (!aberta) {
          onFechar();
        }
      }}
      size="xl"
      title={titulo}
      trail={["Promoções", titulo]}
      loading={enviando}
      error={faltando > 0 ? "Corrija os campos marcados." : falha}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar} disabled={enviando}>
            Cancelar
          </Button>
          <Button type="submit" form={formId} loading={enviando}>
            {nova ? `Criar ${nomeDoTipo}` : "Salvar"}
          </Button>
        </>
      }
    >
      {outraVersao ? (
        <div ref={aviso}>
          <Notice
            tone="warning"
            action={
              <Button
                variant="secondary"
                onClick={() => {
                  const atual = formularioDaRegra(outraVersao);
                  setForm(atual);
                  setComUltima(atual.ultimo !== "");
                  setMarcados({});
                  setMudouFora(false);
                }}
              >
                Carregar a versão atual
              </Button>
            }
          >
            {`Esta regra foi alterada em outro aparelho. Agora: ${textoDaOferta(outraVersao, cardapio.produtos).valor} · ${textoDeQuando(outraVersao)} · ${outraVersao.ativo ? "ligada" : "desativada"}. Salvar de novo substitui pelo que está no formulário.`}
          </Notice>
        </div>
      ) : null}
      <form
        id={formId}
        className="pm-editor"
        noValidate
        onSubmit={(e) => {
          e.preventDefault();
          void salvar();
        }}
      >
        <div>
          <TextField
            label="Nome"
            placeholder={combo ? "Ex.: Dobradinha de chope e batata" : "Ex.: Happy hour de chope"}
            value={form.nome}
            maxLength={80}
            autoComplete="off"
            onChange={(e) => mudar({ nome: e.target.value })}
            error={erros.nome}
          />
          <Grupo nome={combo ? "Preço" : "Desconto"}>
            <div className="pm-campos">
              {nova && !combo ? (
                <Select
                  label="Tipo de desconto"
                  value={form.tipo}
                  onChange={(e) => mudar({ tipo: e.target.value as Tipo })}
                >
                  <option value="percentual">Percentual (%)</option>
                  <option value="valor">Valor fixo (R$)</option>
                </Select>
              ) : null}
              {form.tipo === "percentual" ? (
                <TextField
                  label="Percentual (%)"
                  inputMode="decimal"
                  autoComplete="off"
                  value={form.percentual}
                  onChange={(e) => mudar({ percentual: e.target.value })}
                  error={erros.desconto}
                />
              ) : (
                <MoneyField
                  label={combo ? "Preço do combo" : "Desconto por unidade"}
                  digits={form.centavos}
                  onDigitsChange={(centavos) => mudar({ centavos })}
                  error={erros.desconto}
                />
              )}
            </div>
          </Grupo>
          <Quando form={form} erros={erros} mudar={mudar} comUltima={comUltima} onComUltima={setComUltima} />
          <Grupo nome="Onde vale">
            <div className="pm-linha">
              <Radio
                className="pm-opcao"
                name={`${formId}-onde`}
                label="Todas as unidades"
                checked={form.todasAsUnidades}
                onChange={() => mudar({ todasAsUnidades: true })}
              />
              <Radio
                className="pm-opcao"
                name={`${formId}-onde`}
                label={`Só em ${unidade ?? "esta unidade"}`}
                checked={!form.todasAsUnidades}
                onChange={() => mudar({ todasAsUnidades: false })}
              />
            </div>
          </Grupo>
          <Switch label="Ligada" checked={form.ativo} onCheckedChange={(ativo) => mudar({ ativo })} />
        </div>
        <div>
          <p className="f4-field-label">{combo ? "Quais produtos e quantos de cada" : "Em quais produtos"}</p>
          {base ? (
            <>
              <ProdutosDaRegra regra={base} cardapio={cardapio} precoNovo={precoNovo} />
              <p className="pm-nota">
                Tipo e produtos não mudam depois de criados. Para outro conjunto, desative esta regra e crie outra.
              </p>
            </>
          ) : (
            <>
              <SeletorDeProdutos
                cardapio={cardapio}
                combo={combo}
                quantidades={form.quantidades}
                precoNovo={precoNovo}
                onMudar={(novas) => setForm((atual) => ({ ...atual, quantidades: { ...atual.quantidades, ...novas } }))}
              />
              <ErroDoGrupo texto={erros.produtos} />
            </>
          )}
          <Resumo form={form} previa={previa} cardapio={cardapio} unidade={unidade} />
          {disputa.length > 0 ? (
            <Notice tone="warning">
              {`Conflito com ${nomesEntreAspas(disputa)}: no mesmo produto e momento. Cada item recebe uma promoção só: o combo vem primeiro; entre descontos, vale o maior.`}
            </Notice>
          ) : null}
          <p className="pm-nota">Vale para os próximos lançamentos. O que já foi lançado não muda.</p>
          <p className="pm-nota">Os horários valem no relógio da unidade; as datas seguem o relógio deste aparelho.</p>
        </div>
      </form>
    </BottomSheet>
  );
}
