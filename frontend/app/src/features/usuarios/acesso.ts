import type { components } from "@flow4tech/api-client";

export type Regra = components["schemas"]["RegraDto"];

/**
 * Whether the person's own rules give a permission in the active unit (a deny beats an allow). It only HIDES or SHOWS an
 * action the app has no other way to know about (`GET /sessao/permissoes` does not offer it); the server decides.
 */
export function concede(regras: readonly Regra[], permissao: string, unidadeId: string | null): boolean {
  const valem = regras.filter(
    (r) => r.permissao === permissao && (r.unidadeDaRegraId === null || r.unidadeDaRegraId === unidadeId),
  );
  return valem.length > 0 && valem.every((r) => r.efeito === "allow");
}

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
