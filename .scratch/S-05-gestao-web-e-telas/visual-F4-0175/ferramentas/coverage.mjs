// Which app route answers each prototype screen (window.FLOW_SCREENS), and every app route of frontend/app/src/router.tsx.
export const appRoutes = {
  "/": "redirects to /salao (no screen of its own)",
  "/salao": "10-16", "/salao/comanda/$comandaId": "20-49, 110, 113", "/salao/mesas": "50-53, 111", "/salao/caixa": "60-68, 112", "/salao/cardapio": "70-71, 74", "/salao/cardapio/importar": "72-73", "/salao/pessoas": "75-76",
  "/gestao/comandas": "80-83", "/gestao/agenda": "84", "/gestao/clientes": "85-95", "/gestao/promocoes": "96-100", "/gestao/reservas": "101-104", "/gestao/perfis": "77-78",
  "/salao/entrar": "01-03", "/salao/trocar-senha": "04", "/salao/unidade": "05-06",
};

/** prototype id -> app route (null: the app has no route for it). */
const MAP = {
  comandas: "/salao and /gestao/comandas", "comanda-detalhe": "/salao/comanda/$comandaId", mesas: "/salao/mesas", cardapio: "/salao/cardapio", clientes: "/gestao/clientes", caixa: "/salao/caixa",
  promocoes: "/gestao/promocoes", usuarios: "/salao/pessoas", perfis: "/gestao/perfis", configuracoes: "partial: only the opening agenda has a route (/gestao/agenda)",
  "m-comandas": "/salao", "m-comanda": "/salao/comanda/$comandaId", "m-mesas": "/salao/mesas", "m-sheet-qty": "sheet on /salao/comanda", "m-sheet-send": "sheet on /salao/comanda", "m-sheet-cancel": "sheet on /salao/comanda",
  "m-sheet-close": "sheet on /salao/comanda", "m-sheet-keypad": "sheet on /salao", "m-sheet-name": "sheet on /salao", "m-sheet-queue": "queue bar on /salao/comanda", "m-sheet-unit": "partial: /salao/unidade only right after sign-in",
};

export function prototypeOnly(flow) {
  const missing = flow.filter((s) => s.kind !== "group" && !(s.id in MAP)).map((s) => ({ id: s.id, title: s.title, app: s.app, path: s.path, why: "no app route" }));
  const partial = flow.filter((s) => s.id === "configuracoes" || s.id === "m-sheet-unit").map((s) => ({ id: s.id, title: s.title, app: s.app, path: s.path, why: MAP[s.id] }));
  const notRegistered = [
    { id: "(entry chooser)", title: "Entrar como… (profile chooser)", app: "web", path: "#entry=1", why: "demo-only, the app signs in directly" },
    { id: "(users invite)", title: "Usuários: Convidar pessoa", app: "web", path: "#m=web&screen=usuarios", why: "the API has POST /convites but the app has no invite screen" },
    { id: "(caixa turnos / dia operacional)", title: "Caixa: abas Turnos e Dia operacional", app: "web", path: "#m=web&screen=caixa&jtab=turnos | jtab=dia", why: "no such tabs in /salao/caixa" },
    { id: "(cardapio categorias / novo produto / ficha)", title: "Cardápio: Categorias, Novo produto, Opções, Ficha técnica", app: "web", path: "#m=web&screen=cardapio&ctab=cat", why: "/salao/cardapio only toggles availability, changes the price and imports" },
    { id: "(mobile Agora tab)", title: "Celular: aba Agora (resumo)", app: "mobile", path: "#m=mobile", why: "no app route" },
  ];
  return [...missing, ...partial, ...notRegistered];
}
