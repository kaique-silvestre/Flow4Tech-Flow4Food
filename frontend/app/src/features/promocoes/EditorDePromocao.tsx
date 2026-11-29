import {
  BottomSheet,
  Button,
  Chip,
  formatBRL,
  MoneyField,
  Notice,
  SearchField,
  Skeleton,
  Switch,
  TextField,
} from "@flow4tech/design-system";
import { useEffect, useId, useRef, useState } from "react";
import { buscarProdutos, type Produto } from "../comandas/cardapio";
import { api } from "../sessao/sessao";
import { enviar } from "./dados";
import {
  atravessaMeiaNoite,
  conflitos,
  corpoDeAlteracao,
  corpoDeCriacao,
  DIAS_DA_SEMANA,
  type Erros,
  type Formulario,
  formularioDaRegra,
  formularioNovo,
  nomesEntreAspas,
  type Regra,
  regraDoFormulario,
  type Tipo,
  textoDaOferta,
  textoDeQuando,
  textoDosProdutos,
  validar,
} from "./logica";

/** The prototype offers up to 20 units of a product in one set. */
const QUANTIDADES = Array.from({ length: 21 }, (_, i) => i);

/** The menu as the editor can use it: `permitido` false = the profile cannot read it at all. */
interface Cardapio {
  permitido: boolean;
  produtos: Produto[] | undefined;
  falhou: boolean;
  recarregar: () => void;
}

function soDoCardapio(form: Formulario, produtos: readonly Produto[] | undefined): Formulario {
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

function Produtos({
  cardapio,
  combo,
  quantidades,
  onMudar,
}: {
  cardapio: Cardapio;
  combo: boolean;
  quantidades: Formulario["quantidades"];
  onMudar: (id: string, quantidade: number) => void;
}) {
  const [busca, setBusca] = useState("");
  if (!cardapio.permitido) {
    return <p className="mov-vazio">Seu perfil não vê o cardápio, então não dá para escolher os produtos.</p>;
  }

  if (cardapio.produtos === undefined) {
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

  const marcados = Object.values(quantidades).filter((q) => q > 0).length;
  const visiveis = buscarProdutos(cardapio.produtos, busca);
  return (
    <>
      <SearchField
        label="Buscar produto"
        placeholder="Buscar produto"
        value={busca}
        onChange={(e) => setBusca(e.target.value)}
      />
      <p className="mov-rotulo" role="status">
        {marcados === 0 ? "Nenhum produto marcado" : `${marcados} produto${marcados === 1 ? " marcado" : "s marcados"}`}
      </p>
      {visiveis.length === 0 ? (
        <p className="mov-vazio">
          {busca.trim() === "" ? "Nenhum produto no cardápio." : `Nada com “${busca.trim()}”.`}
        </p>
      ) : (
        <ul className="mov-lista" aria-label="Produtos">
          {visiveis.map((p) => (
            <li key={p.id}>
              {combo ? (
                <div className="div-item">
                  <span className="mov-nome">{p.nome}</span>
                  <span className="mov-num f4-num">{formatBRL(p.precoCentavos)}</span>
                  <select
                    aria-label={`Quantidade de ${p.nome}`}
                    value={quantidades[p.id] ?? 0}
                    onChange={(e) => onMudar(p.id, Number(e.target.value))}
                  >
                    {QUANTIDADES.map((q) => (
                      <option key={q} value={q}>
                        {q}
                      </option>
                    ))}
                  </select>
                </div>
              ) : (
                <label className="mov-linha">
                  <input
                    type="checkbox"
                    checked={(quantidades[p.id] ?? 0) > 0}
                    onChange={(e) => onMudar(p.id, e.target.checked ? 1 : 0)}
                  />
                  <span className="mov-marca" aria-hidden="true" />
                  <span className="mov-nome">{p.nome}</span>
                  <span className="mov-num f4-num">{formatBRL(p.precoCentavos)}</span>
                </label>
              )}
            </li>
          ))}
        </ul>
      )}
    </>
  );
}

/**
 * Create or change one rule: the phone sheet, the side panel on tablet and computer (the same component). Products come last because the list is the long part. A version conflict keeps what was typed.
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
  const erros: Erros = Object.fromEntries(Object.entries(validar(form, nova)).filter(([campo]) => campo in marcados));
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
  const oferta = previa && !validar(form, false).desconto ? textoDaOferta(previa, cardapio.produtos) : null;

  async function salvar() {
    const achados = validar(form, nova);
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
  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => {
        if (!aberta) {
          onFechar();
        }
      }}
      title={nova ? (combo ? "Novo combo" : "Nova promoção") : `Editar ${nomeDoTipo}`}
      description="Vale para os próximos lançamentos. O que já foi lançado não muda."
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
                  setForm(formularioDaRegra(outraVersao));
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
        noValidate
        onSubmit={(e) => {
          e.preventDefault();
          void salvar();
        }}
      >
        <TextField
          label="Nome"
          value={form.nome}
          maxLength={80}
          autoComplete="off"
          onChange={(e) => mudar({ nome: e.target.value })}
          error={erros.nome}
        />
        {nova && !combo ? (
          <div className="div-modos" role="group" aria-label="Tipo de desconto">
            <Chip selected={form.tipo === "percentual"} onClick={() => mudar({ tipo: "percentual" })}>
              Percentual
            </Chip>
            <Chip selected={form.tipo === "valor"} onClick={() => mudar({ tipo: "valor" })}>
              Valor fixo
            </Chip>
          </div>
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

        <p className="mov-rotulo">Quando vale</p>
        <div className="div-modos" role="group" aria-label="Quando vale">
          <Chip selected={form.quando === "recorrente"} onClick={() => mudar({ quando: "recorrente" })}>
            Recorrente
          </Chip>
          <Chip selected={form.quando === "pontual"} onClick={() => mudar({ quando: "pontual" })}>
            Pontual
          </Chip>
        </div>
        {form.quando === "recorrente" ? (
          <>
            <div className="div-modos" role="group" aria-label="Dias da semana">
              {DIAS_DA_SEMANA.map(({ dia, nome }) => {
                const marcado = form.dias.includes(dia);
                return (
                  <Chip
                    key={dia}
                    selected={marcado}
                    onClick={() => mudar({ dias: marcado ? form.dias.filter((d) => d !== dia) : [...form.dias, dia] })}
                  >
                    {nome}
                  </Chip>
                );
              })}
            </div>
            <div className="div-modos">
              <Button variant="secondary" onClick={() => mudar({ dias: [0, 1, 2, 3, 4, 5, 6] })}>
                Todos os dias
              </Button>
              <Button variant="secondary" onClick={() => mudar({ dias: [1, 2, 3, 4, 5] })}>
                Seg a sex
              </Button>
              <Button variant="secondary" onClick={() => mudar({ dias: [0, 6] })}>
                Sáb e dom
              </Button>
            </div>
            <ErroDoGrupo texto={erros.dias} />
          </>
        ) : null}
        <TextField
          label={form.quando === "pontual" ? "Dia" : "Começa em (opcional)"}
          type="date"
          value={form.primeiro}
          onChange={(e) => mudar({ primeiro: e.target.value })}
          error={erros.primeiro}
        />
        <TextField
          label={form.quando === "pontual" ? "Até (opcional)" : "Última data (opcional)"}
          type="date"
          value={form.ultimo}
          onChange={(e) => mudar({ ultimo: e.target.value })}
          error={erros.ultimo}
          hint={form.quando === "pontual" ? "Em branco, vale um dia só." : "Em branco, continua sem data final."}
        />
        <Switch
          label="Só em um horário"
          checked={form.comHorario}
          onCheckedChange={(comHorario) => mudar({ comHorario })}
        />
        {form.comHorario ? (
          <>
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
          </>
        ) : null}

        <p className="mov-rotulo">Onde vale</p>
        <div className="div-modos" role="group" aria-label="Onde vale">
          <Chip selected={form.todasAsUnidades} onClick={() => mudar({ todasAsUnidades: true })}>
            Todas as unidades
          </Chip>
          <Chip selected={!form.todasAsUnidades} onClick={() => mudar({ todasAsUnidades: false })}>
            {`Só em ${unidade ?? "esta unidade"}`}
          </Chip>
        </div>
        <Switch label="Ligada" checked={form.ativo} onCheckedChange={(ativo) => mudar({ ativo })} />

        <p className="mov-rotulo">{combo ? "Produtos e quantidades" : "Em quais produtos"}</p>
        {base ? (
          <>
            <p>{textoDosProdutos(base, cardapio.produtos)}</p>
            <p className="mov-vazio">
              Tipo e produtos não mudam depois de criados. Para outro conjunto, desative esta regra e crie outra.
            </p>
          </>
        ) : (
          <>
            <Produtos
              cardapio={cardapio}
              combo={combo}
              quantidades={form.quantidades}
              onMudar={(id, quantidade) =>
                setForm((atual) => ({ ...atual, quantidades: { ...atual.quantidades, [id]: quantidade } }))
              }
            />
            <ErroDoGrupo texto={erros.produtos} />
          </>
        )}

        {oferta && previa ? (
          <p className="mov-resumo" aria-live="polite">
            {`${oferta.valor}${combo ? " ·" : ""} ${oferta.nota}. ${textoDeQuando(previa)}.`}
          </p>
        ) : null}
        {disputa.length > 0 ? (
          <Notice tone="warning">
            {`Conflito com ${nomesEntreAspas(disputa)}: no mesmo produto e momento. Cada item recebe uma promoção só: o combo vem primeiro; entre descontos, vale o maior.`}
          </Notice>
        ) : null}
        <p className="mov-vazio">Os horários valem no relógio da unidade; as datas seguem o relógio deste aparelho.</p>
      </form>
    </BottomSheet>
  );
}
