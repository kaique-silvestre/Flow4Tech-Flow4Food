import { Notice, Skeleton, TextField } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { AtoSheet } from "../organizacoes/AtoSheet";
import type { Plano } from "./api";
import { definirRetencaoDoPlano, lerRetencaoDoPlano } from "./retencao";

/** The hot period of one plan: empty follows the global one; 1 to 120 months overrides it. */
export function RetencaoDoPlanoSheet({
  plano,
  aoFechar,
  aoConcluir,
}: {
  plano: Plano | undefined;
  aoFechar: () => void;
  aoConcluir: () => void;
}) {
  const queryClient = useQueryClient();
  const atual = useQuery({
    queryKey: ["control", "planos", plano?.id, "retencao"],
    queryFn: () => lerRetencaoDoPlano(plano?.id ?? ""),
    enabled: plano !== undefined,
    retry: false,
  });
  const [texto, setTexto] = useState("");
  useEffect(() => {
    if (atual.data) {
      setTexto(atual.data.quenteMeses === null ? "" : String(atual.data.quenteMeses));
    }
  }, [atual.data]);
  const meses = texto.trim() === "" ? null : Number(texto);
  const invalido = meses !== null && !(Number.isInteger(meses) && meses >= 1 && meses <= 120);

  return (
    <AtoSheet
      aberta={plano !== undefined}
      aoFechar={aoFechar}
      titulo={`Retenção do plano ${plano?.nome ?? ""}`}
      descricao="Prazo dos dados quentes. Em branco, vale o prazo global dos Parâmetros."
      confirmar="Salvar retenção"
      valido={atual.data !== undefined && !invalido}
      campos={
        atual.isError ? (
          <Notice tone="error">Não foi possível carregar a retenção do plano.</Notice>
        ) : atual.data === undefined ? (
          <Skeleton rows={1} label="Carregando a retenção" />
        ) : (
          <TextField
            label="Quente (meses)"
            type="number"
            min={1}
            max={120}
            hint={`Hoje vale ${atual.data.quenteEfetivoMeses} meses.`}
            value={texto}
            error={invalido ? "Use um número inteiro de 1 a 120, ou deixe em branco." : undefined}
            onChange={(e) => setTexto(e.target.value)}
          />
        )
      }
      enviar={(motivo) => definirRetencaoDoPlano(plano?.id ?? "", meses, motivo)}
      aoConcluir={() => {
        void queryClient.invalidateQueries({ queryKey: ["control", "planos"] });
        void queryClient.invalidateQueries({ queryKey: ["control", "organizacoes"] });
        aoConcluir();
      }}
    />
  );
}
