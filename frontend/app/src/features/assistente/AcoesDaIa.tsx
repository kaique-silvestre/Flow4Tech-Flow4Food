import { Notice, SectionCard, Switch } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { gravar } from "../cozinha/dados";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";

const CHAVE = ["assistente", "acoes"] as const;

/** Whether the AI may prepare actions. Off until somebody turns it on; saved at once, where the choice in force was made: the unit, when it has one of its own, or the whole house. */
export function AcoesDaIa() {
  const pode = usePermissoes().pode("ia:configurar-dados");
  const cliente = useQueryClient();
  const [salvando, setSalvando] = useState(false);
  const [falha, setFalha] = useState<string | null>(null);
  const { data, isError } = useQuery({
    queryKey: CHAVE,
    enabled: pode,
    queryFn: async () => {
      const lida = await api.GET("/assistente/acoes");
      if (!lida.data) {
        throw new Error("assistente");
      }

      return lida.data;
    },
  });
  if (!pode || (!data && !isError)) {
    return null;
  }

  async function mudar(ligada: boolean) {
    setSalvando(true);
    const camada = data?.daUnidade ? "unidade" : "organizacao";
    const erro = await gravar(() => api.PUT("/assistente/acoes", { body: { ligada, camada } }));
    await cliente.invalidateQueries({ queryKey: CHAVE });
    setFalha(erro);
    setSalvando(false);
  }

  return (
    <SectionCard
      title="O que a IA pode fazer"
      description={`${data?.daUnidade ? "Vale só para esta unidade." : "Vale para todas as unidades."} Ela mostra um cartão com o que vai ser feito, e nada é gravado antes de a pessoa confirmar. Precisa de "Vendas e comandas" ligado acima.`}
    >
      {data ? (
        <div className="ia-dados">
          <Switch
            label="Abrir comanda, lançar e cancelar itens, dar desconto"
            checked={data.ligada}
            loading={salvando}
            disabled={salvando}
            onCheckedChange={(nova) => void mudar(nova)}
          />
        </div>
      ) : (
        <Notice tone="error">Não foi possível carregar esta opção.</Notice>
      )}
      {falha ? <Notice tone="error">{falha}</Notice> : null}
    </SectionCard>
  );
}
