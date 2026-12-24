import { Button, Notice } from "@flow4tech/design-system";
import { useState } from "react";
import { baixar } from "../relatorios/dados";
import { api } from "../sessao/sessao";

type Formato = "csv" | "xlsx";
type Resultado = "ok" | "negado" | "invalido" | "excede-o-limite" | "falhou";

const MENSAGENS: Record<Exclude<Resultado, "ok">, string> = {
  negado: "Você não tem permissão para exportar esta lista.",
  invalido: "Os filtros da tela não puderam ser exportados. Confira o período e tente de novo.",
  "excede-o-limite": "A lista tem linhas demais para um arquivo. Refine o período ou a situação.",
  falhou: "Não foi possível exportar. Tente de novo.",
};

export interface FiltroExportavel {
  situacao: string;
  categoriaId: string;
  de: string;
  ate: string;
}

/** Downloads the bills list with the filters on screen (GET /exportacoes). */
export async function exportarContas(formato: Formato, f: FiltroExportavel): Promise<Resultado> {
  try {
    const query = {
      lista: "contas-a-pagar",
      formato,
      ...(f.situacao !== "todas" ? { situacao: f.situacao } : {}),
      ...(f.categoriaId ? { categoriaId: f.categoriaId } : {}),
      ...(f.de ? { de: f.de } : {}),
      ...(f.ate ? { ate: f.ate } : {}),
    };
    const { data, response } = await api.GET("/exportacoes", {
      params: { query: query as { lista?: string; formato?: string } },
      parseAs: "blob",
    });
    if (response.status === 403) {
      return "negado";
    }

    if (response.status === 400) {
      return "invalido";
    }

    if (response.status === 422) {
      return "excede-o-limite";
    }

    if (!response.ok || !data) {
      return "falhou";
    }

    baixar(data as Blob, response, `contas-a-pagar.${formato}`);
    return "ok";
  } catch {
    return "falhou";
  }
}

/** "Exportar CSV" and "Exportar Excel" for the list on screen; the caller shows it only with the export permission. */
export function ExportarContas({ filtro }: { filtro: FiltroExportavel }) {
  const [fazendo, setFazendo] = useState<Formato>();
  const [resultado, setResultado] = useState<Resultado>();

  async function exportar(formato: Formato) {
    setFazendo(formato);
    setResultado(undefined);
    setResultado(await exportarContas(formato, filtro));
    setFazendo(undefined);
  }

  return (
    <div role="group" aria-label="Exportar a lista" className="fin-exportar">
      <Button variant="secondary" loading={fazendo === "csv"} disabled={!!fazendo} onClick={() => void exportar("csv")}>
        Exportar CSV
      </Button>
      <Button
        variant="secondary"
        loading={fazendo === "xlsx"}
        disabled={!!fazendo}
        onClick={() => void exportar("xlsx")}
      >
        Exportar Excel
      </Button>
      {resultado && resultado !== "ok" ? <Notice tone="error">{MENSAGENS[resultado]}</Notice> : null}
    </div>
  );
}
