import { BottomSheet, Button, OptionList } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { useState } from "react";
import { lerFila } from "../features/fila/fila";
import { api, definirUnidadeAtiva, useSessao } from "../features/sessao/sessao";

const PENDENTES = "Há ações pendentes de envio. Envie ou remova antes de trocar de unidade.";

/** The units this person works in; the same answer the sign-in unit screen reads. */
export function useUnidades() {
  const sessao = useSessao();
  return useQuery({
    queryKey: ["unidades"],
    enabled: sessao.status === "ativa" && sessao.unidadeAtivaId !== null,
    staleTime: 5 * 60_000,
    queryFn: async () => {
      const { data } = await api.GET("/unidades");
      if (!data) {
        throw new Error("unidades");
      }

      return data;
    },
  });
}

/**
 * Changing the unit of the session from inside the app. The server keeps which unit is active; here nothing read for the previous one survives (cache and open screen start over, on the list).
 * With actions still waiting to be sent it refuses: they belong to comandas of the unit being left.
 */
export function TrocaDeUnidade({ onFechar }: { onFechar: () => void }) {
  const unidades = useUnidades();
  const sessao = useSessao();
  const atual = sessao.status === "ativa" ? sessao.unidadeAtivaId : null;
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [escolhida, setEscolhida] = useState(atual);
  const [trocando, setTrocando] = useState(false);
  const [erro, setErro] = useState<string | undefined>();

  async function trocar(id: string) {
    if (lerFila().length > 0) {
      setErro(PENDENTES);
      return;
    }

    setErro(undefined);
    setTrocando(true);
    try {
      const { data } = await api.POST("/sessao/unidade-ativa", { body: { unidadeDestinoId: id } });
      if (!data) {
        setErro("Não foi possível entrar nesta unidade.");
        return;
      }

      await navigate({ to: "/salao" });
      await queryClient.cancelQueries();
      queryClient.removeQueries();
      definirUnidadeAtiva(id);
      onFechar();
    } catch {
      setErro("Sem conexão. Tente de novo.");
    } finally {
      setTrocando(false);
    }
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => {
        if (!aberta) {
          onFechar();
        }
      }}
      title="Trocar de unidade"
      description="Comandas, mesas e caixa passam a ser da unidade escolhida."
      error={erro}
      loading={trocando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Fechar
          </Button>
          <Button
            loading={trocando}
            disabled={escolhida === null || escolhida === atual}
            onClick={() => escolhida && void trocar(escolhida)}
          >
            Trocar
          </Button>
        </>
      }
    >
      <OptionList
        label="Unidade"
        options={(unidades.data ?? []).map((u) => ({ value: u.id, label: u.nome }))}
        value={escolhida}
        onChange={setEscolhida}
      />
    </BottomSheet>
  );
}
