import { baixar } from "../relatorios/dados";
import { api } from "../sessao/sessao";
import type { Compra } from "./formatos";

/** `pronto`: the phone wants another touch before it opens the sharing sheet, with the file already here. */
export type ResultadoDoPdf = "entregue" | "cancelado" | "pronto" | "mudou" | "negado" | "falhou";

/** A phone or tablet that shares files: there the order goes straight to WhatsApp. A computer downloads, even when it could share. */
export function compartilhaArquivos(): boolean {
  return (
    window.matchMedia?.("(pointer: coarse)").matches === true &&
    typeof navigator.share === "function" &&
    navigator.canShare?.({ files: [new File([], "pedido.pdf", { type: "application/pdf" })] }) === true
  );
}

/** Opens the sharing sheet of the phone. One that refuses the file, or a second touch, gets the download. */
export async function compartilhar(arquivo: File, deNovo = false): Promise<ResultadoDoPdf> {
  try {
    await navigator.share({ files: [arquivo], title: arquivo.name });
    return "entregue";
  } catch (e) {
    const motivo = e instanceof DOMException ? e.name : "";
    if (motivo === "AbortError") {
      return "cancelado";
    }

    // Reading the file took longer than the phone remembers the touch.
    if (motivo === "NotAllowedError" && !deNovo) {
      return "pronto";
    }

    baixar(arquivo, new Response(), arquivo.name);
    return "entregue";
  }
}

/** Reads the PDF of the order and shares or downloads it. The file comes back when it still has to be shared. */
export async function entregarPdf(
  compra: Pick<Compra, "id" | "numero">,
): Promise<{ resultado: ResultadoDoPdf; arquivo?: File }> {
  try {
    const { data, response } = await api.GET("/compras/{id}/pedido/pdf", {
      params: { path: { id: compra.id } },
      parseAs: "blob",
    });
    if (!response.ok || !data) {
      return { resultado: response.status === 403 ? "negado" : response.status === 409 ? "mudou" : "falhou" };
    }

    const nome = `pedido-${compra.numero}.pdf`;
    if (!compartilhaArquivos()) {
      baixar(data as Blob, response, nome);
      return { resultado: "entregue" };
    }

    const arquivo = new File([data as Blob], nome, { type: "application/pdf" });
    return { resultado: await compartilhar(arquivo), arquivo };
  } catch {
    return { resultado: "falhou" };
  }
}
