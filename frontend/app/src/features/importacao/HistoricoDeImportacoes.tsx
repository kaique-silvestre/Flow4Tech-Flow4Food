import {
  Button,
  formatBRL,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  Skeleton,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import {
  atualizarNumeros,
  desfazerCadastro,
  diasEmPalavras,
  type ImportacaoDoHistorico,
  JA_DESFEITA,
  listarImportacoesDoHistorico,
} from "./importacao";

const unidade = (i: ImportacaoDoHistorico) =>
  i.unidadeNome ? `Unidade ${i.unidadeNome}` : "Unidade que não existe mais";

const quando = (iso: string) =>
  new Intl.DateTimeFormat("pt-BR", {
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  }).format(new Date(iso));

type Estado =
  | { passo: "ocioso" }
  | { passo: "confirmando"; id: string }
  | { passo: "desfazendo"; id: string }
  | { passo: "recusada"; id: string; mensagem: string }
  | { passo: "desfeita"; dias: string; jaEstava: boolean };

/** Every import of the history, newest first, with the undo of each: any of them can be undone at any time, and the confirmation says which days leave the reports. */
export function HistoricoDeImportacoes() {
  const queryClient = useQueryClient();
  const lista = useQuery({
    queryKey: ["relatorios", "historico-legado", "importacoes"],
    queryFn: listarImportacoesDoHistorico,
    retry: false,
  });
  const [estado, setEstado] = useState<Estado>({ passo: "ocioso" });

  async function desfazer(i: ImportacaoDoHistorico) {
    setEstado({ passo: "desfazendo", id: i.id });
    const r = await desfazerCadastro("historico", i.id);
    // Whatever the answer (done, refused, lost on the way), the list is read again: a retry never shows a row that is no longer true.
    await atualizarNumeros(queryClient, "relatorios");
    if (r.tipo === "desfeita" || (r.tipo === "recusada" && r.codigo === JA_DESFEITA)) {
      setEstado({
        passo: "desfeita",
        dias: diasEmPalavras(i.dias, i.primeiroDia, i.ultimoDia),
        jaEstava: r.tipo !== "desfeita",
      });
      return;
    }

    setEstado({ passo: "recusada", id: i.id, mensagem: r.mensagem });
  }

  if (lista.isPending) {
    return <Skeleton rows={2} label="Carregando as importações anteriores" />;
  }

  if ((lista.isError && !lista.data) || lista.data === "sem-permissao") {
    return (
      <Notice
        tone="error"
        action={
          lista.isError ? (
            <Button variant="secondary" onClick={() => void lista.refetch()}>
              Tentar novamente
            </Button>
          ) : undefined
        }
      >
        {lista.isError
          ? "Não foi possível carregar as importações anteriores."
          : "Você não tem permissão para ver as importações anteriores."}
      </Notice>
    );
  }

  const importacoes = lista.data;
  return (
    <SectionCard
      title="Importações anteriores"
      description="Qualquer importação pode ser desfeita, a qualquer momento. Os dias dela saem dos relatórios; nada do sistema novo muda."
    >
      {estado.passo === "desfeita" ? (
        <Notice tone="info" title="Importação desfeita">
          {estado.jaEstava
            ? `Esta importação já tinha sido desfeita antes (${estado.dias}). Nada mais foi alterado.`
            : `${estado.dias} saíram dos relatórios.`}
        </Notice>
      ) : null}
      {importacoes.length === 0 ? (
        <p className="imp-lead">Nenhum histórico foi importado ainda.</p>
      ) : (
        <LogList label="Importações do histórico">
          {importacoes.map((i) => {
            const aberta =
              (estado.passo === "confirmando" || estado.passo === "desfazendo" || estado.passo === "recusada") &&
              estado.id === i.id;
            const dias = diasEmPalavras(i.dias, i.primeiroDia, i.ultimoDia);
            return (
              <li key={i.id} className="imh-item">
                <span className="f4-log-text">
                  <b>
                    {quando(i.criadoEm)}
                    {i.criadoPorNome ? ` · ${i.criadoPorNome}` : ""} · {unidade(i)}
                  </b>
                  <small>
                    {dias} · {formatBRL(i.totalCentavos)}
                  </small>
                </span>
                {i.desfeita ? (
                  <ToneBadge tone="neutral">
                    {i.desfeitaEm ? `Desfeita em ${quando(i.desfeitaEm)}` : "Desfeita"}
                  </ToneBadge>
                ) : (
                  <Button
                    variant="secondary"
                    disabled={estado.passo === "desfazendo"}
                    onClick={() => setEstado({ passo: "confirmando", id: i.id })}
                    aria-label={`Desfazer a importação de ${quando(i.criadoEm)}`}
                  >
                    Desfazer
                  </Button>
                )}
                {aberta ? (
                  <section className="imc-desfazer imh-confirmar" aria-label="Confirmar o desfazer">
                    <h3 className="imp-subtitulo">Desfazer esta importação?</h3>
                    <p>
                      Saem dos relatórios da{" "}
                      <strong>{i.unidadeNome ? `unidade ${i.unidadeNome}` : "unidade em que foi importada"}</strong>:{" "}
                      <strong>{dias}</strong>, num total de {formatBRL(i.totalCentavos)}, mesmo que você esteja em outra
                      unidade. Os números do sistema novo não mudam. Dá para importar a planilha de novo depois.
                    </p>
                    {estado.passo === "recusada" ? (
                      <p role="alert" className="f4-field-error">
                        {estado.mensagem}
                      </p>
                    ) : null}
                    <div className="imp-confirmar">
                      <Button
                        variant="secondary"
                        disabled={estado.passo === "desfazendo"}
                        onClick={() => setEstado({ passo: "ocioso" })}
                      >
                        Manter a importação
                      </Button>
                      <Button variant="danger" loading={estado.passo === "desfazendo"} onClick={() => void desfazer(i)}>
                        Desfazer importação
                      </Button>
                    </div>
                  </section>
                ) : null}
              </li>
            );
          })}
        </LogList>
      )}
    </SectionCard>
  );
}
