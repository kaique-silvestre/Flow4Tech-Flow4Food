import { Button, Notice, TextField } from "@flow4tech/design-system";
import { useState } from "react";
import { exportarVendasDoPeriodo, type ResultadoDaExportacaoDeVendas } from "./dados";

const MENSAGENS: Record<Exclude<ResultadoDaExportacaoDeVendas, "ok">, string> = {
  negado: "Você não tem permissão para exportar as vendas.",
  "excede-o-limite": "O período tem vendas demais para um arquivo. Escolha um período menor (até um mês).",
  invalido: "Período inválido. Confira as datas (no máximo um mês).",
  falhou: "Não foi possível exportar. Tente de novo.",
};

interface Props {
  /** The day on screen in the report (`?dia=`); empty means today, which the server resolves. */
  dia: string | undefined;
}

/** "Exportar vendas do período": the two files (comandas and pagamentos) of F4-0256. The caller shows it only with `relatorio:exportar`. */
export function ExportarVendasDoPeriodo({ dia }: Props) {
  const [de, setDe] = useState(dia ?? "");
  const [ate, setAte] = useState(dia ?? "");
  const [exportando, setExportando] = useState(false);
  const [resultado, setResultado] = useState<ResultadoDaExportacaoDeVendas | null>(null);
  const invertido = de !== "" && ate !== "" && ate < de;

  async function exportar() {
    setExportando(true);
    setResultado(null);
    setResultado(await exportarVendasDoPeriodo(de, ate));
    setExportando(false);
  }

  return (
    <div className="relatorios-exportar-vendas" role="group" aria-label="Exportar vendas do período">
      <TextField label="De" type="date" lang="pt-BR" value={de} onChange={(e) => setDe(e.target.value)} />
      <TextField label="Até" type="date" lang="pt-BR" value={ate} onChange={(e) => setAte(e.target.value)} />
      <Button variant="secondary" loading={exportando} disabled={invertido} onClick={() => void exportar()}>
        Exportar vendas do período
      </Button>
      {invertido ? <Notice tone="error">A data final vem antes da inicial.</Notice> : null}
      {resultado === "ok" ? (
        <Notice tone="info">Dois arquivos CSV gerados: comandas e pagamentos. Sem datas, vale o dia de hoje.</Notice>
      ) : resultado ? (
        <Notice tone="error">{MENSAGENS[resultado]}</Notice>
      ) : null}
    </div>
  );
}
