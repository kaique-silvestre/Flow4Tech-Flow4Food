import type { components } from "@flow4tech/api-client";
import { camposDeLimite, textoDosLimites } from "./matriz";

export type Regra = components["schemas"]["RegraDto"];

/** The set after giving or blocking one permission for the whole organization, without limits. */
export function comRegra(regras: readonly Regra[], efeito: "allow" | "deny", permissao: string): Regra[] {
  return [
    ...regras.filter((r) => r.permissao !== permissao || r.unidadeDaRegraId !== null),
    {
      efeito,
      permissao,
      unidadeDaRegraId: null,
      maxPercentual: null,
      maxValorCentavos: null,
      tetoDiarioCentavos: null,
    },
  ];
}

/** The limits of one rule in words ("" when there is none). */
export function limitesDe(r: Regra): string {
  const texto = (v: number | string | null) => (v === null ? "" : String(v));
  return textoDosLimites({
    conceder: true,
    percentual: texto(r.maxPercentual).replace(".", ","),
    valor: texto(r.maxValorCentavos),
    teto: texto(r.tetoDiarioCentavos),
  });
}

/** A grant is asked about first when it removes a block or a limit of this person, or gives without limit what can be limited. */
export function liberarPedeConfirmacao(regras: readonly Regra[], permissao: string): boolean {
  return (
    camposDeLimite(permissao).length > 0 ||
    regras.some(
      (r) => r.permissao === permissao && r.unidadeDaRegraId === null && (r.efeito === "deny" || limitesDe(r) !== ""),
    )
  );
}

export function semRegra(regras: readonly Regra[], alvo: Regra): Regra[] {
  return regras.filter(
    (r) => r.efeito !== alvo.efeito || r.permissao !== alvo.permissao || r.unidadeDaRegraId !== alvo.unidadeDaRegraId,
  );
}

const NAVEGADORES = [
  [/Edg/, "Edge"],
  [/OPR/, "Opera"],
  [/SamsungBrowser/, "Samsung Internet"],
  [/Firefox|FxiOS/, "Firefox"],
  [/Chrome|CriOS/, "Chrome"],
  [/Safari/, "Safari"],
] as const;

const SISTEMAS = [
  [/iPhone/, "no iPhone"],
  [/iPad/, "no iPad"],
  [/Android/, "no Android"],
  [/Windows/, "no Windows"],
  [/Mac OS/, "no Mac"],
  [/Linux/, "no Linux"],
] as const;

/** "Chrome no Android", read from the user agent the session started with. */
export function aparelho(agente: string | null): string {
  const achar = (lista: readonly (readonly [RegExp, string])[]) => lista.find(([r]) => r.test(agente ?? ""))?.[1];
  return [achar(NAVEGADORES), achar(SISTEMAS)].filter(Boolean).join(" ") || "Aparelho não identificado";
}
