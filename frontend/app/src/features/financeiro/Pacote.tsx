import type { components } from "@flow4tech/api-client";
import {
  Button,
  Chip,
  EmptyState,
  Notice,
  SectionCard,
  Skeleton,
  TextField,
  type Tone,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useState } from "react";
import { baixar, useUnidadesDoDre } from "../relatorios/dados";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { dia, hojeIso } from "./logica";

type PacoteDoContador = components["schemas"]["PacoteDoContadorDto"];

const SITUACOES: Record<string, { tom: Tone; texto: string }> = {
  pendente: { tom: "warning", texto: "Preparando" },
  pronto: { tom: "success", texto: "Pronto" },
  falhou: { tom: "alert", texto: "Falhou" },
  expirado: { tom: "neutral", texto: "Expirado" },
};

const FALHAS_DO_PEDIDO: Record<number, string> = {
  400: "Escolha um mês já começado e unidades da sua organização.",
  403: "Você não tem permissão para gerar o pacote dessas unidades.",
  503: "O armazenamento dos pacotes não está configurado neste ambiente.",
};

const FALHAS_DO_DOWNLOAD: Record<number, string> = {
  403: "Você não tem permissão para baixar o pacote.",
  404: "Este pacote não foi encontrado.",
  409: "O pacote ainda não está pronto.",
  410: "O link expirou. Gere o pacote de novo.",
};

const SEM_CONEXAO = "Sem conexão. Tente de novo.";

const nomeDoMes = (iso: string) =>
  new Intl.DateTimeFormat("pt-BR", { month: "long", year: "numeric", timeZone: "UTC" }).format(
    new Date(`${iso}T00:00:00Z`),
  );

/** The month before the current one: the usual month an accountant asks for. */
function mesAnterior(): string {
  const [ano = 0, mes = 0] = hojeIso().split("-").map(Number);
  return mes === 1 ? `${ano - 1}-12` : `${ano}-${String(mes - 1).padStart(2, "0")}`;
}

/** The monthly accountant package (F4-0316): ask for a month and units, follow the preparation, download while valid. */
export function PacoteDoContador() {
  const cache = useQueryClient();
  const podeUnidades = usePermissoes().pode("relatorio:ver-todas-unidades");
  const unidades = useUnidadesDoDre(podeUnidades);
  const [mes, setMes] = useState(mesAnterior);
  const [escolhidas, setEscolhidas] = useState<string[]>([]);
  const [enviando, setEnviando] = useState(false);
  const [baixando, setBaixando] = useState<string>();
  const [falha, setFalha] = useState<string>();
  const consulta = useQuery({
    queryKey: ["financeiro", "pacotes"],
    // While one is being prepared the list asks again; the notice center also tells when it is ready.
    refetchInterval: (q) => (q.state.data?.pacotes.some((p) => p.estado === "pendente") ? 5000 : false),
    queryFn: async () => {
      const { data } = await api.GET("/financeiro/pacotes-contador");
      if (!data) {
        throw new Error("pacotes");
      }

      return data;
    },
  });

  async function pedir(evento: FormEvent) {
    evento.preventDefault();
    if (!mes) {
      setFalha("Escolha o mês.");
      return;
    }

    setFalha(undefined);
    setEnviando(true);
    try {
      const { response } = await api.POST("/financeiro/pacotes-contador", {
        body: { mes: `${mes}-01`, unidadeIds: escolhidas.length > 0 ? escolhidas : null },
      });
      if (response.ok) {
        await cache.invalidateQueries({ queryKey: ["financeiro", "pacotes"] });
      } else {
        setFalha(FALHAS_DO_PEDIDO[response.status] ?? "Não foi possível pedir o pacote. Tente de novo.");
      }
    } catch {
      setFalha(SEM_CONEXAO);
    }

    setEnviando(false);
  }

  async function baixarPacote(p: PacoteDoContador) {
    setFalha(undefined);
    setBaixando(p.id);
    try {
      const { data, response } = await api.GET("/financeiro/pacotes-contador/{id}/arquivo", {
        params: { path: { id: p.id } },
        parseAs: "blob",
      });
      if (response.ok && data) {
        baixar(data as Blob, response, `pacote-contador-${p.mes.slice(0, 7)}.zip`);
      } else {
        setFalha(FALHAS_DO_DOWNLOAD[response.status] ?? "Não foi possível baixar. Tente de novo.");
        await cache.invalidateQueries({ queryKey: ["financeiro", "pacotes"] });
      }
    } catch {
      setFalha(SEM_CONEXAO);
    }

    setBaixando(undefined);
  }

  const nomeDaUnidade = (id: string) => unidades.data?.find((u) => u.id === id)?.nome;

  return (
    <>
      <SectionCard title="Gerar pacote">
        <p className="cdp-nota">
          Um arquivo compactado com vendas, recebimentos, contas, extratos, DRE, CMV e as notas de compra do mês. O link
          vale por 7 dias e cada download fica registrado. Sem unidade marcada, vale só a unidade atual.
        </p>
        <form onSubmit={(e) => void pedir(e)} noValidate className="est-campos fin-form">
          <TextField
            label="Mês"
            type="month"
            lang="pt-BR"
            value={mes}
            max={hojeIso().slice(0, 7)}
            onChange={(e) => setMes(e.target.value)}
          />
          {podeUnidades && unidades.data && unidades.data.length > 1 ? (
            <fieldset className="cdp-chips" aria-label="Unidades (nenhuma marcada: só a unidade atual)">
              {unidades.data.map((u) => (
                <Chip
                  key={u.id}
                  selected={escolhidas.includes(u.id)}
                  onClick={() =>
                    setEscolhidas((atual) =>
                      atual.includes(u.id) ? atual.filter((x) => x !== u.id) : [...atual, u.id],
                    )
                  }
                >
                  {u.nome}
                </Chip>
              ))}
            </fieldset>
          ) : null}
          <div>
            <Button type="submit" loading={enviando}>
              Gerar pacote
            </Button>
          </div>
        </form>
      </SectionCard>

      {falha ? <Notice tone="error">{falha}</Notice> : null}

      {consulta.isPending ? (
        <Skeleton rows={3} label="Carregando os pacotes" />
      ) : !consulta.data ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar os pacotes.
        </Notice>
      ) : consulta.data.pacotes.length === 0 ? (
        <EmptyState title="Nenhum pacote pedido">Escolha o mês e gere o primeiro.</EmptyState>
      ) : (
        <ul className="cdp-lista" aria-label="Pacotes pedidos">
          {consulta.data.pacotes.map((p) => {
            const situacao = SITUACOES[p.estado] ?? { tom: "neutral" as const, texto: p.estado };
            const nomes = p.unidades.map(nomeDaUnidade).filter(Boolean).join(", ");
            return (
              <li key={p.id} className="cdp-linha">
                <div className="cdp-topo">
                  <span>{nomeDoMes(p.mes)}</span>
                  <ToneBadge tone={situacao.tom}>{situacao.texto}</ToneBadge>
                </div>
                <div>
                  <small className="cdp-nota">
                    {[
                      nomes,
                      `Pedido em ${dia(hojeIso(new Date(p.criadoEm)))}`,
                      p.estado === "pronto" && p.expiraEm ? `Disponível até ${dia(hojeIso(new Date(p.expiraEm)))}` : "",
                    ]
                      .filter(Boolean)
                      .join(" · ")}
                  </small>
                </div>
                {p.estado === "pronto" ? (
                  <div>
                    <Button
                      variant="secondary"
                      aria-label={`Baixar o pacote de ${nomeDoMes(p.mes)}`}
                      loading={baixando === p.id}
                      disabled={!!baixando}
                      onClick={() => void baixarPacote(p)}
                    >
                      Baixar
                    </Button>
                  </div>
                ) : null}
              </li>
            );
          })}
        </ul>
      )}
    </>
  );
}
