import { Notice, SectionCard, Switch } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { gravar } from "../cozinha/dados";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";

const CHAVE = ["assistente", "dados"] as const;
const NOMES: Record<string, string> = {
  vendas: "Vendas e comandas",
  cozinha: "Cozinha",
  estoque: "Estoque e compras",
  caixa: "Caixa",
  financeiro: "Contas, DRE e resultado de eventos",
  cardapio: "Preço, custo e lucro dos produtos",
};

/** Which subjects of the house the AI may look at. Each switch is saved at once and holds for every unit. */
export function DadosParaAIa() {
  const pode = usePermissoes().pode("ia:configurar-dados");
  const cliente = useQueryClient();
  const [salvando, setSalvando] = useState<string | null>(null);
  const [falha, setFalha] = useState<string | null>(null);
  const consulta = useQuery({
    queryKey: CHAVE,
    enabled: pode,
    queryFn: async () => {
      const { data } = await api.GET("/assistente/dados");
      if (!data) {
        throw new Error("assistente");
      }

      return data;
    },
  });
  if (!pode || consulta.isPending) {
    return null;
  }

  async function mudar(assunto: string, ligada: boolean) {
    setSalvando(assunto);
    const erro = await gravar(() =>
      api.PUT("/assistente/dados/{assunto}", { params: { path: { assunto } }, body: { ligada } }),
    );
    await cliente.invalidateQueries({ queryKey: CHAVE });
    setFalha(erro);
    setSalvando(null);
  }

  return (
    <SectionCard
      title="O que a IA pode consultar"
      description="Vale para todas as unidades. Cada pessoa recebe só o que já pode ver, e dados de clientes nunca são enviados."
    >
      <div className="ia-dados">
        {consulta.data?.map(({ id, ligada }) => (
          <Switch
            key={id}
            label={NOMES[id] ?? id}
            checked={ligada}
            loading={salvando === id}
            disabled={salvando !== null}
            onCheckedChange={(nova) => void mudar(id, nova)}
          />
        ))}
      </div>
      {consulta.isError ? <Notice tone="error">Não foi possível carregar os assuntos.</Notice> : null}
      {falha ? <Notice tone="error">{falha}</Notice> : null}
    </SectionCard>
  );
}
