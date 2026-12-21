import { dataHora } from "../texto";
import type { Assinatura } from "./api";

export const acesso = (nivel: Assinatura["acesso"]) =>
  nivel === "total" ? "Total" : nivel === "leitura" ? "Somente leitura (consulta e exportação)" : "Nenhum";

/** One sentence under the strip: what the state means for the organization right now. */
export function descricaoDoEstado(a: Assinatura): string {
  switch (a.estado) {
    case "em_teste":
      return `Em teste até ${dataHora(a.testeFim)}.`;
    case "ativa":
      return a.emAtraso ? "Ativa, em atraso: dentro da tolerância." : "Ativa: acesso total.";
    case "suspensa":
      return `Suspensa${a.motivo ? `: ${a.motivo}` : ""}. ${a.modo === "leitura" ? "Só leitura." : "Sem acesso."}`;
    case "bloqueada":
      return "Bloqueada: sem acesso. Só o super admin libera.";
    default:
      return a.leituraAte ? `Encerrada. Leitura e exportação até ${dataHora(a.leituraAte)}.` : "Encerrada.";
  }
}
