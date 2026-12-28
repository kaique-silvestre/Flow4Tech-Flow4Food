import { Notice, SectionCard, Select } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { gravar } from "../cozinha/dados";
import { api } from "../sessao/sessao";
import { CHAVE_DO_CONSUMO, emTokens, perguntasNoTeto, useConsumo } from "./consumo";

const CHAVE = ["assistente", "limites"] as const;
const POR_DIA = [10, 20, 50, 100, 200];
const TETOS = [1, 5, 10, 20, 50, 100].map((mi) => mi * 1_000_000);

const comAtual = (opcoes: readonly number[], atual: number | null) =>
  [...new Set([...opcoes, ...(atual === null ? [] : [atual])])].sort((a, b) => a - b);

/** What each person may ask in a day and what the house may use in a month (F4-0375). Each choice is saved at once. */
export function LimitesDeUso({ veConsumo }: { veConsumo: boolean }) {
  const cliente = useQueryClient();
  const [falha, setFalha] = useState<string | null>(null);
  const [salvando, setSalvando] = useState(false);
  const { data: consumo } = useConsumo(veConsumo);
  const { data: limites, isError } = useQuery({
    queryKey: CHAVE,
    queryFn: async () => {
      const { data } = await api.GET("/assistente/limites");
      if (!data) {
        throw new Error("limites");
      }

      return data;
    },
  });
  if (isError) {
    return <Notice tone="error">Não foi possível carregar os limites.</Notice>;
  }

  if (!limites) {
    return null;
  }

  const porDia = Number(limites.mensagensPorDia);
  const teto = limites.tetoMensal == null ? null : Number(limites.tetoMensal);
  const cabem = teto === null ? null : perguntasNoTeto(teto, consumo);

  async function salvar(mensagensPorDia: number, tetoMensal: number | null) {
    setSalvando(true);
    const erro = await gravar(() => api.PUT("/assistente/limites", { body: { mensagensPorDia, tetoMensal } }));
    await Promise.all([CHAVE, CHAVE_DO_CONSUMO].map((queryKey) => cliente.invalidateQueries({ queryKey })));
    setFalha(erro);
    setSalvando(false);
  }

  return (
    <SectionCard title="Limites" description="Para o gasto com a conta de IA não passar do que você quer.">
      <div className="ia-limites">
        <Select
          label="Perguntas por pessoa, por dia"
          hint="Vale para cada pessoa, somando todas as unidades."
          value={String(porDia)}
          disabled={salvando}
          onChange={(e) => void salvar(Number(e.target.value), teto)}
        >
          {comAtual(POR_DIA, porDia).map((n) => (
            <option key={n} value={n}>
              {n}
            </option>
          ))}
        </Select>
        <Select
          label="Teto do mês para a casa"
          hint={
            cabem === null
              ? "Token é a medida que a conta de IA cobra. No teto, o assistente para até o mês virar."
              : `Dá para umas ${cabem.toLocaleString("pt-BR")} perguntas, pelo uso deste mês. No teto, o assistente para até o mês virar.`
          }
          value={teto === null ? "" : String(teto)}
          disabled={salvando}
          onChange={(e) => void salvar(porDia, e.target.value === "" ? null : Number(e.target.value))}
        >
          <option value="">Sem teto</option>
          {comAtual(TETOS, teto).map((t) => (
            <option key={t} value={t}>
              {emTokens(t)}
            </option>
          ))}
        </Select>
      </div>
      {falha ? <Notice tone="error">{falha}</Notice> : null}
    </SectionCard>
  );
}
