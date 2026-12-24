import { BottomSheet, Button, Notice, Skeleton } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { api } from "../../sessao/sessao";

const CHAVE = ["calendario", "ical"] as const;

/** Read-only iCal address (F4-0312): status, generate (replaces the old one), revoke; the address is shown once, right after generating. */
export function AssinaturaIcal({ onFechar }: { onFechar: () => void }) {
  const queryClient = useQueryClient();
  const estado = useQuery({
    queryKey: CHAVE,
    queryFn: async () => {
      const { data } = await api.GET("/calendario/ical");
      if (!data) {
        throw new Error("ical");
      }

      return data;
    },
  });
  const [endereco, setEndereco] = useState<string | null>(null);
  const [copiado, setCopiado] = useState(false);
  const [ocupado, setOcupado] = useState(false);
  const [erro, setErro] = useState<string | null>(null);

  async function executar(acao: "gerar" | "revogar") {
    setOcupado(true);
    setErro(null);
    setCopiado(false);
    try {
      if (acao === "gerar") {
        const { data } = await api.POST("/calendario/ical");
        if (!data) {
          throw new Error("gerar");
        }

        setEndereco(`${window.location.origin}${data.caminho}`);
      } else {
        const { response } = await api.DELETE("/calendario/ical");
        if (!response.ok) {
          throw new Error("revogar");
        }

        setEndereco(null);
      }

      await queryClient.invalidateQueries({ queryKey: CHAVE });
    } catch {
      setErro(acao === "gerar" ? "Não foi possível gerar o endereço." : "Não foi possível revogar o endereço.");
    }

    setOcupado(false);
  }

  const existe = estado.data?.existe === true;
  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => {
        if (!aberta) {
          onFechar();
        }
      }}
      size="md"
      title="Assinar no seu calendário"
      description="Um endereço só seu, somente leitura, para o Google Agenda, Apple Calendário ou Outlook."
      trail={["Calendário", "Assinatura"]}
      loading={ocupado}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Fechar
          </Button>
          {existe ? (
            <Button variant="secondary" onClick={() => void executar("revogar")} disabled={ocupado}>
              Revogar
            </Button>
          ) : null}
          <Button onClick={() => void executar("gerar")} loading={ocupado} disabled={estado.data === undefined}>
            {existe ? "Gerar novo endereço" : "Gerar endereço"}
          </Button>
        </>
      }
    >
      {estado.isPending ? <Skeleton rows={2} label="Carregando a assinatura" /> : null}
      {estado.isError ? <Notice tone="error">Não foi possível carregar a assinatura.</Notice> : null}
      {erro ? <Notice tone="error">{erro}</Notice> : null}
      {estado.data && !existe ? <p>Você ainda não tem um endereço de assinatura.</p> : null}
      {existe && !endereco ? (
        <p>
          Você tem um endereço ativo. Por segurança ele não é mostrado de novo; gerar outro troca o atual, e revogar faz
          o calendário parar de atualizar.
        </p>
      ) : null}
      {endereco ? (
        <div>
          <Notice tone="warning">
            Copie agora: este endereço não aparece de novo. Quem tiver o link vê seu calendário.
          </Notice>
          <input className="f4-input" readOnly aria-label="Endereço da assinatura" value={endereco} />
          <Button
            variant="secondary"
            size="sm"
            onClick={() => void navigator.clipboard?.writeText(endereco).then(() => setCopiado(true))}
          >
            {copiado ? "Copiado" : "Copiar link"}
          </Button>
        </div>
      ) : null}
    </BottomSheet>
  );
}
