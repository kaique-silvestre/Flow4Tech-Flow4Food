import { BottomSheet, Button, Notice, Radio, Skeleton, Tab, TabList, TabPanel, Tabs } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { lazy, type ReactNode, Suspense, useId, useState } from "react";
import { carregarItem, concluirTarefa, confirmarPresenca, excluirItem } from "./dados";
import type { EstadoDoFinanceiro } from "./FinanceiroDoEvento";
import {
  diaPorExtenso,
  ESCOPOS,
  type Escopo,
  ehTarefa,
  horario,
  type ItemDoCalendario,
  NOME_DA_RESPOSTA,
  NOME_DA_SITUACAO,
  type Ocorrencia,
  situacao,
  textoDaRecorrencia,
  textoDoLembrete,
  VISIBILIDADES,
} from "./logica";

/** Loaded only when the tab is opened: most people never see it. */
const FinanceiroDoEvento = lazy(() => import("./FinanceiroDoEvento"));

interface Props {
  ocorrencia: Ocorrencia;
  unidades: ReadonlyMap<string, string>;
  gerencia: boolean;
  /** The signed-in account: a responsible person of an item that asks for confirmation answers here. */
  conta: string | null;
  /** The person may tick this task (manager or responsible). */
  podeMarcar: boolean;
  /** A task the person sees but may not tick: the sheet says why instead of hiding the question. */
  tarefaDeOutro: boolean;
  /** The money tab, for who may see it where the platform turned it on; null = the sheet is the common one and nothing hints at values. */
  financeiro: { editar: boolean; verProdutos: boolean; gerarConta: boolean } | null;
  onFechar: () => void;
  onEditar: (item: ItemDoCalendario, ocorrencia: Ocorrencia) => void;
  /** Something changed on the server (marked, deleted): the page reads the window again and says it. */
  onMudou: (aviso: string) => void;
}

/** One occurrence read: when, where, the series, its situation; who manages may edit or delete it (a series asks which part), who may tick a task does it here. */
export function DetalheDaOcorrencia({
  ocorrencia: o,
  unidades,
  gerencia,
  conta,
  podeMarcar,
  tarefaDeOutro,
  financeiro,
  onFechar,
  onEditar,
  onMudou,
}: Props) {
  const item = useQuery({ queryKey: ["calendario", "item", o.itemId], queryFn: () => carregarItem(o.itemId) });
  const [excluindo, setExcluindo] = useState(false);
  const [escopo, setEscopo] = useState<Escopo>("esta");
  const [enviando, setEnviando] = useState(false);
  const [falha, setFalha] = useState<string | undefined>();
  const [aba, setAba] = useState<"evento" | "financeiro">("evento");
  const [doFinanceiro, setDoFinanceiro] = useState<EstadoDoFinanceiro>("nada");
  const formId = useId();
  const estado = situacao(o);
  const tarefa = ehTarefa(o);
  const onde = o.unidadeId === null ? "Toda a organização" : (unidades.get(o.unidadeId) ?? "Esta unidade");

  async function marcar() {
    setEnviando(true);
    setFalha(undefined);
    const resposta = await concluirTarefa(o.itemId, o.dataOriginal, !o.concluida);
    setEnviando(false);
    if (resposta.ok) {
      onMudou(o.concluida ? `“${o.titulo}” reaberta.` : `“${o.titulo}” concluída.`);
      return;
    }

    setFalha(resposta.mensagem);
  }

  const minhaConfirmacao = o.pedeConfirmacao && conta !== null && o.responsaveis.includes(conta);
  const minhaResposta = o.confirmacoes.find((c) => c.usuarioId === conta)?.estado;

  async function responder(resposta: "aceito" | "recusado") {
    setEnviando(true);
    setFalha(undefined);
    const r = await confirmarPresenca(o.itemId, resposta);
    setEnviando(false);
    if (r.ok) {
      onMudou(resposta === "aceito" ? `Presença em “${o.titulo}” confirmada.` : `Você recusou “${o.titulo}”.`);
      return;
    }

    setFalha(r.mensagem);
  }

  async function excluir() {
    setEnviando(true);
    setFalha(undefined);
    const efetivo: Escopo = o.recorrente ? escopo : "todas";
    if (!item.data) {
      setEnviando(false);
      return;
    }

    const resposta = await excluirItem(
      o.itemId,
      efetivo,
      o.recorrente ? o.dataOriginal : undefined,
      Number(item.data.versao),
    );
    setEnviando(false);
    if (resposta.ok) {
      onMudou(
        efetivo === "esta"
          ? `Dia ${o.data.split("-").reverse().join("/")} de “${o.titulo}” removido.`
          : `“${o.titulo}” excluído.`,
      );
      return;
    }

    if (resposta.codigo === "versao-desatualizada") {
      void item.refetch();
    }

    setFalha(resposta.mensagem);
  }

  const comAbas = financeiro !== null && !tarefa && !excluindo;
  const noFinanceiro = comAbas && aba === "financeiro";

  const rodape = noFinanceiro ? (
    <>
      <Button variant="secondary" onClick={onFechar} disabled={doFinanceiro === "enviando"}>
        Fechar
      </Button>
      {doFinanceiro === "nada" ? null : (
        <Button type="submit" form={formId} loading={doFinanceiro === "enviando"}>
          Salvar valores
        </Button>
      )}
    </>
  ) : excluindo ? (
    <>
      <Button variant="secondary" onClick={() => setExcluindo(false)} disabled={enviando}>
        Voltar
      </Button>
      <Button variant="danger" onClick={() => void excluir()} loading={enviando}>
        {o.recorrente && escopo === "esta" ? "Pular esta ocorrência" : "Excluir"}
      </Button>
    </>
  ) : (
    <>
      <Button variant="secondary" onClick={onFechar} disabled={enviando}>
        Fechar
      </Button>
      {gerencia ? (
        <Button variant="secondary" onClick={() => setExcluindo(true)} disabled={enviando || !item.data}>
          Excluir
        </Button>
      ) : null}
      {gerencia ? (
        <Button
          variant={podeMarcar ? "secondary" : "primary"}
          onClick={() => item.data && onEditar(item.data, o)}
          disabled={enviando || !item.data}
        >
          Editar
        </Button>
      ) : null}
      {minhaConfirmacao ? (
        <>
          <Button
            variant="secondary"
            onClick={() => void responder("recusado")}
            disabled={enviando || minhaResposta === "recusado"}
          >
            Recusar
          </Button>
          <Button onClick={() => void responder("aceito")} disabled={enviando || minhaResposta === "aceito"}>
            Aceitar
          </Button>
        </>
      ) : null}
      {podeMarcar ? (
        <Button onClick={() => void marcar()} loading={enviando}>
          {o.concluida ? "Reabrir tarefa" : "Marcar como concluída"}
        </Button>
      ) : null}
    </>
  );

  const ficha: ReactNode = (
    <>
      <dl className="cal-ficha">
        <div>
          <dt>Quando</dt>
          <dd>
            {horario(o)}
            {o.horaFim && o.horaFim < (o.horaInicio ?? "") ? " (termina no dia seguinte)" : ""}
          </dd>
        </div>
        <div>
          <dt>Onde vale</dt>
          <dd>{onde}</dd>
        </div>
        <div>
          <dt>Quem vê</dt>
          <dd>{VISIBILIDADES.find((v) => v.value === o.visibilidade)?.label ?? "Toda a unidade"}</dd>
        </div>
        {o.pedeConfirmacao ? (
          <div>
            <dt>Confirmações</dt>
            <dd>
              <ul className="cal-confirmacoes">
                {o.responsaveis.map((r) => (
                  <li key={r} data-estado={o.confirmacoes.find((c) => c.usuarioId === r)?.estado ?? "sem-resposta"}>
                    {r === conta ? "Você" : r.slice(0, 8)}:{" "}
                    {NOME_DA_RESPOSTA[o.confirmacoes.find((c) => c.usuarioId === r)?.estado ?? "sem-resposta"] ??
                      "Sem resposta"}
                  </li>
                ))}
              </ul>
            </dd>
          </div>
        ) : null}
        {estado ? (
          <div>
            <dt>Situação</dt>
            <dd data-situacao={estado}>{NOME_DA_SITUACAO[estado]}</dd>
          </div>
        ) : null}
        {o.descricao ? (
          <div>
            <dt>Descrição</dt>
            <dd className="cal-descricao">{o.descricao}</dd>
          </div>
        ) : null}
        <div>
          <dt>Repetição</dt>
          <dd>
            {!o.recorrente
              ? "Não se repete"
              : item.data?.recorrencia
                ? textoDaRecorrencia(item.data.recorrencia)
                : item.isError
                  ? "Se repete (não foi possível ler a regra)"
                  : "Se repete"}
          </dd>
        </div>
        {o.lembreteMinutos === null || o.lembreteMinutos === undefined ? null : (
          <div>
            <dt>Lembrete</dt>
            <dd>{textoDoLembrete(Number(o.lembreteMinutos))}</dd>
          </div>
        )}
        {o.editada ? (
          <div>
            <dt>Esta ocorrência</dt>
            <dd>Foi alterada só nesta data.</dd>
          </div>
        ) : null}
      </dl>
      {item.isPending && gerencia ? <Skeleton rows={1} label="Carregando o item" /> : null}
      {item.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" size="sm" onClick={() => void item.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível ler o item inteiro.
        </Notice>
      ) : null}
      {tarefaDeOutro ? (
        <Notice tone="info">
          Só quem é responsável pela tarefa, ou quem gerencia o calendário, marca como concluída.
        </Notice>
      ) : null}
    </>
  );

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => {
        if (!aberta) {
          onFechar();
        }
      }}
      size="md"
      title={o.titulo}
      description={`${tarefa ? "Tarefa" : "Evento"} · ${diaPorExtenso(o.data)}`}
      trail={["Calendário", o.titulo]}
      loading={enviando}
      error={falha}
      footer={rodape}
    >
      {excluindo ? (
        <div className="cal-exclusao">
          <p>
            {o.recorrente
              ? "Este item se repete. O que você quer excluir?"
              : `Excluir “${o.titulo}”? Isso não pode ser desfeito.`}
          </p>
          {o.recorrente ? (
            <fieldset className="cal-escopos" disabled={enviando}>
              <legend className="f4-field-label">O que excluir</legend>
              {ESCOPOS.map((e) => (
                <Radio
                  key={e.value}
                  name="escopo-exclusao"
                  label={e.value === "esta" ? "Só esta ocorrência (pular)" : e.label}
                  description={e.dica}
                  checked={escopo === e.value}
                  onChange={() => setEscopo(e.value)}
                />
              ))}
            </fieldset>
          ) : null}
        </div>
      ) : comAbas ? (
        <Tabs value={aba} onValueChange={(v) => setAba(v as typeof aba)} className="cal-tabs">
          <TabList aria-label="Partes do evento">
            <Tab value="evento">Evento</Tab>
            <Tab value="financeiro">Financeiro</Tab>
          </TabList>
          <TabPanel value="evento">{ficha}</TabPanel>
          <TabPanel value="financeiro">
            <Suspense fallback={<Skeleton rows={4} label="Carregando os custos" />}>
              <FinanceiroDoEvento
                itemId={o.itemId}
                data={o.recorrente ? o.dataOriginal : null}
                dia={o.data}
                editar={financeiro.editar}
                verProdutos={financeiro.verProdutos}
                gerarConta={financeiro.gerarConta}
                formId={formId}
                onEstado={setDoFinanceiro}
              />
            </Suspense>
          </TabPanel>
        </Tabs>
      ) : (
        ficha
      )}
    </BottomSheet>
  );
}
