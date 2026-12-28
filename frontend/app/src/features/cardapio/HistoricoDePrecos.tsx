import type { components } from "@flow4tech/api-client";
import { Button, formatBRL, LogItem, LogList, Notice, SectionCard, Skeleton } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { api } from "../sessao/sessao";

type PrecoMudado = components["schemas"]["PrecoMudadoDto"];

/** The server sends at most this many changes. */
const LIMITE = 100;
const NOMES: Record<string, string> = { normal: "Preço normal", promocao: "Promoção", unidade: "Preço desta unidade" };
const ORIGENS: Record<string, string> = { planilha: "por planilha", simulador: "pelo simulador" };
const quando = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });
const data = (iso: string) => quando.format(new Date(iso));

function mudanca({ deCentavos, paraCentavos }: PrecoMudado) {
  const de = deCentavos === null ? null : formatBRL(Number(deCentavos));
  const para = paraCentavos === null ? null : formatBRL(Number(paraCentavos));
  if (para === null) {
    return `saiu, era ${de}`;
  }

  // The same price on both sides is a promotion that only changed its dates.
  return de === null ? `passou a ${para}` : de === para ? `${para}, novo período` : `de ${de} para ${para}`;
}

function detalhe({ em, quem, origem, inicio, fim }: PrecoMudado) {
  const periodo = inicio && fim ? `vale de ${data(inicio)} a ${data(fim)}` : null;
  return [data(em), quem, ORIGENS[origem], periodo].filter(Boolean).join(" · ");
}

/** Who changed the price of a product, when, and from how much to how much; read only when asked for. */
export function HistoricoDePrecos({ produtoId }: { produtoId: string }) {
  const [aberto, setAberto] = useState(false);
  const historico = useQuery({
    queryKey: ["cardapio", "historico-de-precos", produtoId],
    enabled: aberto,
    queryFn: async () => {
      const { data } = await api.GET("/cardapio/produtos/{id}/historico-de-precos", {
        params: { path: { id: produtoId } },
      });
      if (!data) {
        throw new Error("historico");
      }

      return data;
    },
  });

  return (
    <SectionCard
      title="Histórico de preços"
      actions={
        <Button variant="ghost" aria-expanded={aberto} onClick={() => setAberto(!aberto)}>
          {aberto ? "Esconder" : "Ver histórico"}
        </Button>
      }
    >
      {!aberto ? null : historico.isError ? (
        <Notice tone="error">Não foi possível carregar o histórico.</Notice>
      ) : !historico.data ? (
        <Skeleton rows={2} label="Carregando o histórico" />
      ) : historico.data.length === 0 ? (
        <p className="cdp-nota">O preço ainda não mudou.</p>
      ) : (
        <>
          <LogList label="Mudanças de preço">
            {historico.data.map((m) => (
              <LogItem key={m.id} title={`${NOMES[m.tipo] ?? "Preço"}: ${mudanca(m)}`} detail={detalhe(m)} />
            ))}
          </LogList>
          {historico.data.length >= LIMITE ? (
            <p className="cdp-nota">{`Mostrando as ${LIMITE} mudanças mais recentes.`}</p>
          ) : null}
        </>
      )}
    </SectionCard>
  );
}
