import { EmptyState, Notice } from "@flow4tech/design-system";
import type { EstadoDaAssinatura } from "../features/sessao/assinatura";

/** Days before the end of a trial from which the banner starts. */
const DIAS_DO_AVISO_DO_TESTE = 7;

const dia = (iso: string) => new Date(iso).toLocaleDateString("pt-BR");

function Contato({ estado }: { estado: EstadoDaAssinatura }) {
  const { email, telefone } = estado.contato;
  const partes = [email, telefone].filter((p) => p !== "");
  return partes.length === 0 ? null : <> Fale com a Flow4Tech: {partes.join(" · ")}.</>;
}

/** The strip above the screen: the trial about to end, the payment late but still inside the tolerance, and the read-only state. Nothing for an organization in good standing. */
export function AvisoDeAssinatura({ estado }: { estado: EstadoDaAssinatura | undefined }) {
  if (estado === undefined || estado.acesso === "nenhum") {
    return null;
  }

  if (estado.acesso === "leitura") {
    return (
      <Notice tone="warning" title="Somente leitura">
        Você pode consultar e exportar, mas não alterar nada.
        {estado.estado === "encerrada" && estado.leituraAte ? ` O acesso termina em ${dia(estado.leituraAte)}.` : null}
        <Contato estado={estado} />
      </Notice>
    );
  }

  if (estado.emTolerancia && estado.fimDaTolerancia) {
    return (
      <Notice tone="warning" title="Pagamento em atraso">
        O acesso continua até {dia(estado.fimDaTolerancia)}. Depois disso o app passa a só leitura.
        <Contato estado={estado} />
      </Notice>
    );
  }

  const dias = estado.diasRestantesDoTeste;
  if (estado.estado === "em_teste" && dias !== null && dias <= DIAS_DO_AVISO_DO_TESTE) {
    return (
      <Notice
        tone="info"
        title={dias <= 0 ? "Seu teste termina hoje" : `Seu teste termina em ${dias === 1 ? "1 dia" : `${dias} dias`}`}
      >
        Depois disso o acesso muda conforme o plano.
        <Contato estado={estado} />
      </Notice>
    );
  }

  return null;
}

/** The screen of an organization with no access: suspended, blocked (neutral, no reason) or ended. It replaces the content; the person leaves by the menu or signs out. */
export function TelaDaAssinatura({ estado }: { estado: EstadoDaAssinatura }) {
  const titulo =
    estado.estado === "suspensa"
      ? "Acesso suspenso"
      : estado.estado === "encerrada"
        ? "Assinatura encerrada"
        : "Acesso indisponível no momento";
  return (
    <EmptyState title={titulo}>
      {estado.texto ?? "Fale com a Flow4Tech para saber mais."}
      {estado.estado === "suspensa" && estado.motivo ? ` Motivo: ${estado.motivo}.` : null}
      <Contato estado={estado} />
    </EmptyState>
  );
}
