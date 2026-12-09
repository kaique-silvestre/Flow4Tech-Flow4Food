import { Button, Checkbox, Notice, SectionCard, Select, Switch, TextField, ToneBadge } from "@flow4tech/design-system";
import { type FormEvent, useState } from "react";
import { api } from "../sessao/sessao";
import { enviar } from "./dados";
import { type Colaborador, type Comissao, lerPercentual, textoDaBase, textoDoPercentual } from "./logica";

type Tri = "herdar" | "sim" | "nao";

interface Props {
  comissao: Comissao;
  colaboradores: readonly Colaborador[];
  unidade: string | undefined;
  /** The caller may read who works here, to pick the waiter of an exception. */
  veColaboradores: boolean;
  onMudou: () => void;
}

const triDe = (vigente: boolean, daOrganizacao: boolean): Tri =>
  vigente === daOrganizacao ? "herdar" : vigente ? "sim" : "nao";
const boolDe = (tri: Tri): boolean | undefined => (tri === "herdar" ? undefined : tri === "sim");

function Retorno({ aviso }: { aviso: { ok: boolean; texto: string } | null }) {
  return aviso ? (
    <p role={aviso.ok ? "status" : "alert"} className={aviso.ok ? "eq-nota" : "f4-field-error"}>
      {aviso.texto}
    </p>
  ) : null;
}

/** The rule of the whole organization: percentage, the base, and whether the units may change it. */
function DaOrganizacao({ comissao, onMudou }: Pick<Props, "comissao" | "onMudou">) {
  const org = comissao.daOrganizacao;
  const [percentual, setPercentual] = useState(String(org.percentual).replace(".", ","));
  const [taxa, setTaxa] = useState(org.incluirTaxaDeServico);
  const [descontos, setDescontos] = useState(org.abaterDescontos);
  const [travar, setTravar] = useState(org.travadaPelaOrganizacao);
  const [erro, setErro] = useState<string | undefined>();
  const [aviso, setAviso] = useState<{ ok: boolean; texto: string } | null>(null);
  const [enviando, setEnviando] = useState(false);

  async function salvar(e: FormEvent) {
    e.preventDefault();
    setAviso(null);
    const valor = lerPercentual(percentual);
    if (valor === undefined) {
      setErro("Informe um percentual de 0 a 100, com até duas casas.");
      return;
    }

    setErro(undefined);
    setEnviando(true);
    const r = await enviar(() =>
      api.PUT("/equipe/comissao", {
        body: {
          camada: "organizacao",
          percentual: valor,
          incluirTaxaDeServico: taxa,
          abaterDescontos: descontos,
          travado: travar,
        },
      }),
    );
    setEnviando(false);
    setAviso(r.ok ? { ok: true, texto: "Regra da organização salva." } : { ok: false, texto: r.mensagem });
    if (r.ok) {
      onMudou();
    }
  }

  return (
    <SectionCard
      title="Regra padrão da organização"
      description="Percentual simples sobre a venda do garçom. Vale para vendas novas; cada comanda guarda a regra usada."
    >
      <form className="eq-form" onSubmit={(e) => void salvar(e)} noValidate>
        <TextField
          label="Percentual (%)"
          inputMode="decimal"
          value={percentual}
          onChange={(e) => setPercentual(e.target.value)}
          error={erro}
          autoComplete="off"
        />
        <Checkbox
          label="Incluir a taxa de serviço na base"
          description="Desmarcado, a comissão é sobre a venda sem a taxa de serviço."
          checked={taxa}
          onChange={(e) => setTaxa(e.target.checked)}
        />
        <Checkbox
          label="Abater os descontos da base"
          checked={descontos}
          onChange={(e) => setDescontos(e.target.checked)}
        />
        <Switch label="Travar para as unidades" checked={travar} onCheckedChange={setTravar} />
        <p className="eq-nota">Travada, nenhuma unidade pode mudar a regra.</p>
        <div className="eq-acoes">
          <Button type="submit" loading={enviando}>
            Salvar regra
          </Button>
        </div>
        <Retorno aviso={aviso} />
      </form>
    </SectionCard>
  );
}

/** What this unit does with the rule: its own values, or none (blank follows the organization). */
function DaUnidade({ comissao, unidade, onMudou }: Pick<Props, "comissao" | "unidade" | "onMudou">) {
  const { vigente, daOrganizacao: org } = comissao;
  const travada = vigente.travadaPelaOrganizacao;
  // A value equal to the organization's is shown as "follows": the server does not say which layer each one came from.
  const [percentual, setPercentual] = useState(
    vigente.percentual === org.percentual ? "" : String(vigente.percentual).replace(".", ","),
  );
  const [taxa, setTaxa] = useState<Tri>(triDe(vigente.incluirTaxaDeServico, org.incluirTaxaDeServico));
  const [descontos, setDescontos] = useState<Tri>(triDe(vigente.abaterDescontos, org.abaterDescontos));
  const [erro, setErro] = useState<string | undefined>();
  const [aviso, setAviso] = useState<{ ok: boolean; texto: string } | null>(null);
  const [enviando, setEnviando] = useState(false);

  async function salvar(e: FormEvent) {
    e.preventDefault();
    setAviso(null);
    const valor = percentual.trim() === "" ? null : (lerPercentual(percentual) ?? undefined);
    if (valor === undefined) {
      setErro("Informe um percentual de 0 a 100, com até duas casas, ou deixe em branco.");
      return;
    }

    setErro(undefined);
    setEnviando(true);
    const r = await enviar(() =>
      api.PUT("/equipe/comissao", {
        body: {
          camada: "unidade",
          percentual: valor,
          incluirTaxaDeServico: boolDe(taxa) ?? null,
          abaterDescontos: boolDe(descontos) ?? null,
        },
      }),
    );
    setEnviando(false);
    setAviso(r.ok ? { ok: true, texto: "Regra da unidade salva." } : { ok: false, texto: r.mensagem });
    if (r.ok) {
      onMudou();
    }
  }

  const opcoes = (
    <>
      <option value="herdar">Seguir a organização</option>
      <option value="sim">Sim</option>
      <option value="nao">Não</option>
    </>
  );
  return (
    <SectionCard
      title="Nesta unidade"
      description={`Vale hoje: ${textoDoPercentual(vigente.percentual)} ${textoDaBase(vigente)}.`}
      actions={travada ? <ToneBadge tone="warning">Travada pela organização</ToneBadge> : undefined}
    >
      {unidade === undefined ? (
        <Notice tone="info">Escolha uma unidade para mudar a regra dela.</Notice>
      ) : (
        <form className="eq-form" onSubmit={(e) => void salvar(e)} noValidate>
          {travada ? (
            <p className="eq-nota eq-motivo">A organização travou esta regra: a unidade não pode mudá-la.</p>
          ) : null}
          <fieldset className="eq-form" disabled={travada || enviando}>
            <TextField
              label="Percentual da unidade (%)"
              hint={`Em branco, segue a organização (${textoDoPercentual(org.percentual)}).`}
              inputMode="decimal"
              value={percentual}
              onChange={(e) => setPercentual(e.target.value)}
              error={erro}
              autoComplete="off"
            />
            <Select
              label="Incluir a taxa de serviço na base"
              value={taxa}
              onChange={(e) => setTaxa(e.target.value as Tri)}
            >
              {opcoes}
            </Select>
            <Select
              label="Abater os descontos da base"
              value={descontos}
              onChange={(e) => setDescontos(e.target.value as Tri)}
            >
              {opcoes}
            </Select>
          </fieldset>
          <div className="eq-acoes">
            <Button type="submit" loading={enviando} disabled={travada}>
              Salvar nesta unidade
            </Button>
          </div>
          <Retorno aviso={aviso} />
        </form>
      )}
    </SectionCard>
  );
}

/** The percentage of one waiter, which wins over every layer. */
function Excecoes({ comissao, colaboradores, veColaboradores, onMudou }: Omit<Props, "unidade">) {
  const [escolhido, setEscolhido] = useState("");
  const [percentual, setPercentual] = useState("");
  const [erro, setErro] = useState<string | undefined>();
  const [aviso, setAviso] = useState<{ ok: boolean; texto: string } | null>(null);
  const [emCurso, setEmCurso] = useState<string | null>(null);
  const candidatos = colaboradores.filter((c) => c.ativo && c.funcao === "garcom" && c.excecao === null);

  async function definir(id: string, valor: number | null) {
    setAviso(null);
    setEmCurso(id);
    const r = await enviar(() =>
      api.PUT("/equipe/colaboradores/{id}/comissao", { params: { path: { id } }, body: { percentual: valor } }),
    );
    setEmCurso(null);
    setAviso(
      r.ok
        ? { ok: true, texto: valor === null ? "Percentual próprio removido." : "Percentual próprio salvo." }
        : { ok: false, texto: r.mensagem },
    );
    if (r.ok) {
      setEscolhido("");
      setPercentual("");
      onMudou();
    }
    return r.ok;
  }

  async function adicionar(e: FormEvent) {
    e.preventDefault();
    const valor = lerPercentual(percentual);
    if (escolhido === "" || valor === undefined) {
      setErro(escolhido === "" ? "Escolha o garçom." : "Informe um percentual de 0 a 100, com até duas casas.");
      return;
    }

    setErro(undefined);
    await definir(escolhido, valor);
  }

  return (
    <SectionCard title="Percentual próprio" description="Vence a regra padrão. Só garçom tem.">
      {comissao.excecoes.length === 0 ? (
        <p className="eq-nota">Ninguém tem percentual próprio.</p>
      ) : (
        <ul className="eq-lista" aria-label="Garçons com percentual próprio">
          {comissao.excecoes.map((x) => (
            <li key={x.colaboradorId}>
              <span>
                <strong>{x.nome}</strong>
                {x.ativo ? null : <small>Inativo</small>}
              </span>
              <span className="eq-acoes">
                <strong className="f4-num">{textoDoPercentual(x.percentual)}</strong>
                <Button
                  variant="secondary"
                  size="sm"
                  aria-label={`Remover o percentual próprio de ${x.nome}`}
                  loading={emCurso === x.colaboradorId}
                  disabled={emCurso !== null}
                  onClick={() => void definir(x.colaboradorId, null)}
                >
                  Remover
                </Button>
              </span>
            </li>
          ))}
        </ul>
      )}
      {veColaboradores ? (
        <form className="eq-nova" onSubmit={(e) => void adicionar(e)} noValidate>
          <Select label="Garçom" value={escolhido} onChange={(e) => setEscolhido(e.target.value)}>
            <option value="">Escolha…</option>
            {candidatos.map((c) => (
              <option key={c.id} value={c.id}>
                {c.nome}
              </option>
            ))}
          </Select>
          <TextField
            label="Percentual (%)"
            inputMode="decimal"
            value={percentual}
            onChange={(e) => setPercentual(e.target.value)}
            autoComplete="off"
          />
          <Button type="submit" variant="secondary" loading={emCurso === escolhido && escolhido !== ""}>
            Definir
          </Button>
        </form>
      ) : null}
      {erro ? (
        <p role="alert" className="f4-field-error">
          {erro}
        </p>
      ) : null}
      <Retorno aviso={aviso} />
    </SectionCard>
  );
}

/** The commission rule in layers (prototype `eqRegraHtml`): the organization's, this unit's, and the waiter's own. */
export function RegraDeComissao(props: Props) {
  return (
    <div className="eq-regra">
      <div className="eq-duas">
        <DaOrganizacao comissao={props.comissao} onMudou={props.onMudou} />
        <DaUnidade comissao={props.comissao} unidade={props.unidade} onMudou={props.onMudou} />
      </div>
      <Excecoes
        comissao={props.comissao}
        colaboradores={props.colaboradores}
        veColaboradores={props.veColaboradores}
        onMudou={props.onMudou}
      />
    </div>
  );
}
