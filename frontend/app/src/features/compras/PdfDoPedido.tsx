import { Button, Notice } from "@flow4tech/design-system";
import { useState } from "react";
import type { Compra } from "./formatos";
import { compartilhaArquivos, compartilhar, entregarPdf, type ResultadoDoPdf } from "./pdf";

const FALHAS: Partial<Record<ResultadoDoPdf, string>> = {
  negado: "Você não tem permissão para isso.",
  mudou: "O pedido mudou. Feche e abra de novo.",
  falhou: "Não foi possível gerar o PDF. Confira a conexão e tente de novo.",
};

/** The order as a file for the supplier (F4-0369): the phone shares it, the computer downloads it. Says when it left; whoever uses it decides what that means. */
export function BotaoDoPdf({ compra, onEntregue }: { compra: Compra; onEntregue: () => void }) {
  const [resultado, setResultado] = useState<ResultadoDoPdf>();
  const [gerando, setGerando] = useState(false);
  /** Read already, waiting for one more touch. */
  const [arquivo, setArquivo] = useState<File>();
  const falha = resultado && FALHAS[resultado];

  async function entregar() {
    setGerando(true);
    setResultado(undefined);
    const feito = arquivo ? { resultado: await compartilhar(arquivo, true), arquivo } : await entregarPdf(compra);
    setGerando(false);
    setResultado(feito.resultado);
    setArquivo(feito.resultado === "pronto" ? feito.arquivo : undefined);
    if (feito.resultado === "entregue") {
      onEntregue();
    }
  }

  return (
    <>
      <Button variant="secondary" size="sm" loading={gerando} onClick={() => void entregar()}>
        {compartilhaArquivos() ? "Compartilhar PDF" : "Baixar PDF"}
      </Button>
      {falha ? <Notice tone="error">{falha}</Notice> : null}
      {resultado === "pronto" ? (
        <Notice tone="info">O PDF está pronto. Toque em Compartilhar PDF de novo.</Notice>
      ) : null}
    </>
  );
}
