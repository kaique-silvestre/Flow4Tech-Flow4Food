import { BottomSheet, Button, Radio, Select, Switch, Textarea, TextField } from "@flow4tech/design-system";
import { type FormEvent, useEffect, useId, useRef, useState } from "react";
import { alterarItem, criarItem } from "./dados";
import {
  CORES,
  type Erros,
  ESCOPOS,
  type Escopo,
  type Formulario,
  FREQUENCIAS,
  formularioDo,
  formularioNovo,
  type ItemDoCalendario,
  LEMBRETES,
  type Ocorrencia,
  paraCorpo,
  terminaNoDiaSeguinte,
  VISIBILIDADES,
  type Visibilidade,
  validar,
} from "./logica";

interface Props {
  /** The item being edited with the occurrence the person came from; null creates one. */
  existente: { item: ItemDoCalendario; ocorrencia: Ocorrencia } | null;
  tipoNovo: Formulario["tipo"];
  /** The day the new item starts on (the day being looked at). */
  diaInicial: string;
  /** The signed-in account: the "I am responsible" switch adds or removes it, other people stay as they are. */
  conta: string | null;
  /** `calendario:compartilhar`: without it an item stays personal. */
  compartilhar: boolean;
  onFechar: () => void;
  onSalvo: (aviso: string) => void;
  /** The server says the item was changed elsewhere: the page reads the window again. */
  onDesatualizado: () => void;
}

/** The form of an event or a task (prototype `calForm`). A repeating one asks which part the change is for; one occurrence alone keeps the series' rule. */
export function EditorDeItem({
  existente,
  tipoNovo,
  diaInicial,
  conta,
  compartilhar,
  onFechar,
  onSalvo,
  onDesatualizado,
}: Props) {
  const formId = useId();
  const item = existente?.item ?? null;
  const serieDoItem = item?.recorrencia != null;
  const [escopo, setEscopo] = useState<Escopo>(serieDoItem ? "esta" : "todas");
  const [form, setForm] = useState<Formulario>(
    item && existente
      ? formularioDo(item, serieDoItem ? existente.ocorrencia.dataOriginal : item.data)
      : formularioNovo(tipoNovo, diaInicial, conta, compartilhar ? "unidade" : "pessoal"),
  );
  const [marcados, setMarcados] = useState(false);
  const [tentativa, setTentativa] = useState(0);
  const formulario = useRef<HTMLFormElement>(null);
  const [enviando, setEnviando] = useState(false);
  const [falha, setFalha] = useState<string | undefined>();
  // Editing one occurrence alone never changes the rule of the series.
  const regraEditavel = !(serieDoItem && escopo === "esta");
  const erros: Erros = marcados ? validar(form, regraEditavel) : {};
  const mudar = (parte: Partial<Formulario>) => setForm((f) => ({ ...f, ...parte }));
  const tarefa = form.tipo === "tarefa";
  const nova = item === null;
  const euResponsavel = conta !== null && form.responsaveis.includes(conta);

  function trocarEscopo(novo: Escopo) {
    setEscopo(novo);
    if (item && existente) {
      // The date field is the series start for "todas", the day of the occurrence otherwise.
      mudar({ data: novo === "todas" ? item.data : existente.ocorrencia.dataOriginal });
    }
  }

  async function salvar(e: FormEvent) {
    e.preventDefault();
    setMarcados(true);
    setFalha(undefined);
    if (Object.keys(validar(form, regraEditavel)).length > 0 || enviando) {
      setTentativa((n) => n + 1);
      return;
    }

    setEnviando(true);
    const corpo = paraCorpo(form, regraEditavel, item === null || form.visibilidade !== item.visibilidade);
    const resposta =
      item && existente
        ? await alterarItem(
            item.id,
            corpo,
            Number(item.versao),
            escopo,
            serieDoItem ? existente.ocorrencia.dataOriginal : undefined,
          )
        : await criarItem(corpo);
    setEnviando(false);
    if (resposta.ok) {
      onSalvo(`“${corpo.titulo ?? ""}” ${nova ? "criado" : "salvo"}.`);
      return;
    }

    if (resposta.codigo === "versao-desatualizada") {
      onDesatualizado();
    }

    setFalha(resposta.mensagem);
  }

  // After a refused submit the first invalid field takes the focus, which also scrolls it into view inside the sheet.
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs once per refused attempt, not on every keystroke.
  useEffect(() => {
    if (tentativa > 0) {
      formulario.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
    }
  }, [tentativa]);

  const titulo = nova ? (tarefa ? "Nova tarefa" : "Novo evento") : item.titulo;
  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => {
        if (!aberta) {
          onFechar();
        }
      }}
      size="lg"
      title={titulo}
      description={
        nova ? "Aparece no calendário da unidade, ou de toda a organização." : "Mude o que precisar e salve."
      }
      trail={["Calendário", titulo]}
      loading={enviando}
      error={Object.keys(erros).length > 0 ? "Corrija os campos marcados." : falha}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar} disabled={enviando}>
            Cancelar
          </Button>
          <Button type="submit" form={formId} loading={enviando}>
            {nova ? (tarefa ? "Criar tarefa" : "Criar evento") : "Salvar"}
          </Button>
        </>
      }
    >
      <form ref={formulario} id={formId} className="cal-form" onSubmit={(e) => void salvar(e)} noValidate>
        <fieldset className="cal-form" disabled={enviando}>
          {serieDoItem ? (
            <fieldset className="cal-escopos">
              <legend className="f4-field-label">Esta alteração vale para</legend>
              {ESCOPOS.map((e) => (
                <Radio
                  key={e.value}
                  name="escopo-edicao"
                  label={e.label}
                  description={e.dica}
                  checked={escopo === e.value}
                  onChange={() => trocarEscopo(e.value)}
                />
              ))}
            </fieldset>
          ) : null}
          <TextField
            label="Título"
            value={form.titulo}
            onChange={(e) => mudar({ titulo: e.target.value })}
            error={erros.titulo}
            autoComplete="off"
            maxLength={120}
          />
          <Textarea
            label="Descrição (opcional)"
            value={form.descricao}
            onChange={(e) => mudar({ descricao: e.target.value })}
            rows={3}
            maxLength={1000}
          />
          <TextField
            label={serieDoItem && escopo === "todas" ? "Começa em" : "Dia"}
            type="date"
            value={form.data}
            onChange={(e) => mudar({ data: e.target.value })}
            error={erros.data}
          />
          <Switch
            label="Dia inteiro"
            checked={form.diaInteiro}
            onCheckedChange={(diaInteiro) => mudar({ diaInteiro })}
          />
          {form.diaInteiro ? null : (
            <div className="cal-horas">
              <TextField
                label="Início"
                type="time"
                value={form.horaInicio}
                onChange={(e) => mudar({ horaInicio: e.target.value })}
                error={erros.horaInicio}
              />
              <TextField
                label="Fim (opcional)"
                type="time"
                value={form.horaFim}
                onChange={(e) => mudar({ horaFim: e.target.value })}
                error={erros.horaFim}
                hint={terminaNoDiaSeguinte(form) ? "Termina no dia seguinte." : undefined}
              />
            </div>
          )}
          <fieldset className="cal-cores">
            <legend className="f4-field-label">Cor</legend>
            <div className="cal-cores-lista">
              {CORES.map((c) => (
                <label key={c.valor} className="cal-cor" style={{ "--cor": c.valor } as React.CSSProperties}>
                  <input
                    type="radio"
                    name="cor"
                    checked={form.cor === c.valor}
                    onChange={() => mudar({ cor: c.valor })}
                  />
                  <span>{c.nome}</span>
                </label>
              ))}
            </div>
          </fieldset>
          <Select
            label="Quem vê"
            value={form.visibilidade}
            onChange={(e) => {
              const visibilidade = e.target.value as Visibilidade;
              mudar({ visibilidade, daOrganizacao: visibilidade === "organizacao" });
            }}
          >
            {VISIBILIDADES.filter((v) => !v.compartilha || compartilhar || v.value === form.visibilidade).map((v) => (
              <option key={v.value} value={v.value}>
                {v.label}
              </option>
            ))}
          </Select>
          {tarefa && conta ? (
            <Switch
              label={euResponsavel ? "Eu sou responsável" : "Sem mim como responsável"}
              checked={euResponsavel}
              onCheckedChange={(marcado) =>
                mudar({
                  responsaveis: marcado ? [...form.responsaveis, conta] : form.responsaveis.filter((r) => r !== conta),
                })
              }
            />
          ) : null}
          {form.responsaveis.length > 0 ? (
            <Switch
              label="Pedir confirmação dos responsáveis"
              checked={form.pedeConfirmacao}
              onCheckedChange={(pedeConfirmacao) => mudar({ pedeConfirmacao })}
            />
          ) : null}
          <Select
            label="Lembrete"
            hint={
              form.responsaveis.length > 0
                ? "Quem é responsável recebe o lembrete."
                : "Sem responsável, o lembrete vai para você."
            }
            value={form.lembrete}
            onChange={(e) => mudar({ lembrete: e.target.value })}
          >
            {LEMBRETES.map((l) => (
              <option key={l.value} value={l.value}>
                {l.label}
              </option>
            ))}
          </Select>
          {regraEditavel ? (
            <div className="cal-secao">
              <Select
                label="Repetir"
                value={form.frequencia}
                onChange={(e) => mudar({ frequencia: e.target.value as Formulario["frequencia"] })}
              >
                <option value="">Não repete</option>
                {FREQUENCIAS.map(([valor, nome]) => (
                  <option key={valor} value={valor}>
                    {nome}
                  </option>
                ))}
              </Select>
              {form.frequencia === "" ? null : (
                <div className="cal-horas">
                  <TextField
                    label="A cada quantos períodos"
                    type="number"
                    inputMode="numeric"
                    min={1}
                    max={99}
                    value={form.intervalo}
                    onChange={(e) => mudar({ intervalo: e.target.value })}
                    error={erros.intervalo}
                  />
                  <Select
                    label="Termina"
                    value={form.termino}
                    onChange={(e) => mudar({ termino: e.target.value as Formulario["termino"] })}
                  >
                    <option value="nunca">Nunca</option>
                    <option value="data">Em uma data</option>
                    <option value="vezes">Depois de N vezes</option>
                  </Select>
                </div>
              )}
              {form.frequencia !== "" && form.termino === "data" ? (
                <TextField
                  label="Última data"
                  type="date"
                  value={form.terminaEm}
                  onChange={(e) => mudar({ terminaEm: e.target.value })}
                  error={erros.terminaEm}
                />
              ) : null}
              {form.frequencia !== "" && form.termino === "vezes" ? (
                <TextField
                  label="Quantas vezes"
                  type="number"
                  inputMode="numeric"
                  min={1}
                  max={999}
                  value={form.vezes}
                  onChange={(e) => mudar({ vezes: e.target.value })}
                  error={erros.vezes}
                />
              ) : null}
            </div>
          ) : (
            <p className="cal-nota">Só esta ocorrência muda. A regra de repetição continua a mesma.</p>
          )}
        </fieldset>
      </form>
    </BottomSheet>
  );
}
