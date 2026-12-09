import type { components } from "@flow4tech/api-client";
import { BottomSheet, Button, Notice, Select, SheetBody, Skeleton, Switch, TextField } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { type FormEvent, useId, useState } from "react";
import type { Permissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { type Insumo, lerQuantidade, medidasDe, quantidade } from "./logica";

type Regra = components["schemas"]["RegraDeAlertaDto"];

const CHAVE_GERAL = "estoque.alerta-percentual";
const FALHA = "Não foi possível salvar. Tente de novo.";
const TIPOS: Record<string, string> = { geral: "Usar a regra geral", fixo: "Valor fixo", percentual: "Porcentagem" };

function resumoDaVersao(v: Regra["historico"][number], base: string) {
  const ideal = v.ideal === null ? "" : `, ideal ${quantidade(Number(v.ideal), base)}`;
  const valor =
    v.tipo === "fixo"
      ? `: ${quantidade(Number(v.valor), base)}`
      : v.tipo === "percentual"
        ? `: ${Number(v.valor)}%`
        : "";
  return `${TIPOS[v.tipo]}${valor}${ideal}`;
}

/** The warning rule of one item in this unit: the limit in force, the form, silencing and the history. */
export function AlertaDoInsumo({ insumo, permissoes }: { insumo: Insumo; permissoes: Permissoes }) {
  const consulta = useQuery({
    queryKey: ["estoque", "alerta", insumo.id],
    queryFn: async () => {
      const { data } = await api.GET("/estoque/insumos/{id}/alerta", { params: { path: { id: insumo.id } } });
      if (!data) {
        throw new Error("alerta");
      }

      return data;
    },
    gcTime: 0,
  });
  if (!consulta.data) {
    return consulta.isError ? (
      <Notice tone="error">Não foi possível carregar o alerta.</Notice>
    ) : (
      <Skeleton rows={3} label="Carregando o alerta" />
    );
  }

  const regra = consulta.data;
  const base = insumo.unidadeBase;
  return (
    <>
      <p>
        {regra.limite === null
          ? "Este insumo não avisa: informe um valor fixo ou o estoque ideal."
          : `Avisa com ${quantidade(Number(regra.limite), base)} ou menos.`}{" "}
        Regra geral da unidade: {Number(regra.percentualGeral)}% do ideal.
      </p>
      {permissoes.pode("estoque:alerta-configurar") ? (
        <Formulario key={String(regra.versao)} insumo={insumo} regra={regra} onMudou={() => void consulta.refetch()} />
      ) : null}
      {regra.historico.length > 0 ? (
        <>
          <h3 className="est-titulo">Histórico do alerta</h3>
          <ul className="cdp-lista" aria-label="Histórico do alerta">
            {regra.historico.map((v) => (
              <li key={String(v.versao)} className="cdp-linha">
                {resumoDaVersao(v, base)}
                <small className="cdp-nota">
                  {v.quem} · {new Date(v.quando).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" })}
                </small>
              </li>
            ))}
          </ul>
        </>
      ) : null}
    </>
  );
}

function Formulario({ insumo, regra, onMudou }: { insumo: Insumo; regra: Regra; onMudou: () => void }) {
  const multiplo = medidasDe(insumo.unidadeBase)[0] as string;
  const fator = multiplo === insumo.unidadeBase ? 1 : 1000;
  const digitado = (v: number | string | null, divisor: number) =>
    v === null ? "" : String(Number(v) / divisor).replace(".", ",");
  const [tipo, setTipo] = useState(regra.tipo);
  const [valor, setValor] = useState(digitado(regra.valor, regra.tipo === "fixo" ? fator : 1));
  const [ideal, setIdeal] = useState(digitado(regra.ideal, fator));
  const [silenciado, setSilenciado] = useState(regra.silenciado);
  const [falha, setFalha] = useState<string>();
  const [enviando, setEnviando] = useState(false);

  async function enviar(fazer: () => Promise<Response>, depois: () => void) {
    setFalha(undefined);
    setEnviando(true);
    try {
      const resposta = await fazer();
      if (resposta.ok) {
        depois();
      } else {
        setFalha(
          resposta.status === 409
            ? "A regra mudou em outro aparelho. Feche e abra de novo."
            : resposta.status === 400
              ? "Confira os valores: a porcentagem vai até 100 e pede o estoque ideal."
              : FALHA,
        );
      }
    } catch {
      setFalha("Sem conexão. Tente de novo.");
    }

    setEnviando(false);
  }

  function salvar(evento: FormEvent) {
    evento.preventDefault();
    const ler = (texto: string) => (texto.trim() === "0" ? 0 : lerQuantidade(texto));
    const novoValor = tipo === "geral" ? null : ler(valor);
    const novoIdeal = ideal.trim() === "" ? null : lerQuantidade(ideal);
    if ((tipo !== "geral" && novoValor === null) || (ideal.trim() !== "" && novoIdeal === null)) {
      setFalha("Informe números com até 3 casas.");
      return;
    }

    void enviar(
      async () =>
        (
          await api.PUT("/estoque/insumos/{id}/alerta", {
            params: { path: { id: insumo.id } },
            body: { tipo, valor: novoValor, ideal: novoIdeal, medida: multiplo, versao: Number(regra.versao) },
          })
        ).response,
      onMudou,
    );
  }

  const silenciar = (novo: boolean) =>
    void enviar(
      async () =>
        (
          await api.PUT("/estoque/insumos/{id}/alerta/silencio", {
            params: { path: { id: insumo.id } },
            body: { silenciado: novo },
          })
        ).response,
      () => setSilenciado(novo),
    );

  return (
    <form onSubmit={salvar} noValidate>
      <fieldset className="est-campos" disabled={enviando}>
        <div className="cdp-campos">
          <Select
            label="Regra"
            value={tipo}
            onChange={(e) => {
              setTipo(e.target.value);
              setValor("");
            }}
          >
            {Object.entries(TIPOS).map(([chave, rotulo]) => (
              <option key={chave} value={chave}>
                {rotulo}
              </option>
            ))}
          </Select>
          {tipo === "geral" ? null : (
            <TextField
              label={tipo === "fixo" ? "Avisar com" : "Porcentagem do ideal"}
              hint={tipo === "fixo" ? `Em ${multiplo}` : "De 1 a 100"}
              inputMode="decimal"
              value={valor}
              onChange={(e) => setValor(e.target.value)}
            />
          )}
          <TextField
            label="Estoque ideal"
            hint={`Opcional, em ${multiplo}`}
            inputMode="decimal"
            value={ideal}
            onChange={(e) => setIdeal(e.target.value)}
          />
        </div>
        {falha ? <Notice tone="error">{falha}</Notice> : null}
        <Button type="submit" size="sm" loading={enviando}>
          Salvar alerta
        </Button>
        <Switch label="Silenciar este insumo" checked={silenciado} onCheckedChange={silenciar} />
      </fieldset>
    </form>
  );
}

/** The percentage of the ideal stock that warns every item of this unit without its own rule (layered setting; its history is the one of the settings). */
export function RegraGeralSheet({ onFechar }: { onFechar: () => void }) {
  const id = useId();
  const consulta = useQuery({
    queryKey: ["estoque", "alerta-geral"],
    queryFn: async () => {
      const { data } = await api.GET("/configuracoes");
      const opcao = data?.find((c) => c.chave === CHAVE_GERAL);
      if (!opcao) {
        throw new Error("configuracao");
      }

      return opcao.valor;
    },
    gcTime: 0,
  });
  const [digitado, setDigitado] = useState<string>();
  const [falha, setFalha] = useState<string>();
  const [enviando, setEnviando] = useState(false);
  const valor = digitado ?? consulta.data ?? "";

  async function salvar(evento: FormEvent) {
    evento.preventDefault();
    setFalha(undefined);
    setEnviando(true);
    try {
      const { response } = await api.PUT("/configuracoes/{chave}", {
        params: { path: { chave: CHAVE_GERAL } },
        body: { camada: "unidade", valor: valor.trim(), travado: null, vigenteAPartirDe: null, motivo: null },
      });
      if (response.ok) {
        onFechar();
        return;
      }

      setFalha(response.status === 400 ? "Informe um número de 0 a 100." : FALHA);
    } catch {
      setFalha("Sem conexão. Tente de novo.");
    }

    setEnviando(false);
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && onFechar()}
      title="Regra geral de alerta"
      description="Vale para os insumos desta unidade sem regra própria e com estoque ideal."
      error={falha ?? (consulta.isError ? "Não foi possível carregar a regra." : undefined)}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Cancelar
          </Button>
          <Button type="submit" form={id} loading={enviando} disabled={!consulta.data}>
            Salvar
          </Button>
        </>
      }
    >
      <SheetBody>
        <form id={id} onSubmit={(e) => void salvar(e)} noValidate>
          {consulta.data === undefined ? (
            <Skeleton rows={1} label="Carregando a regra" />
          ) : (
            <TextField
              label="Porcentagem do estoque ideal"
              hint="0 desliga"
              inputMode="numeric"
              value={valor}
              onChange={(e) => setDigitado(e.target.value)}
            />
          )}
        </form>
      </SheetBody>
    </BottomSheet>
  );
}
