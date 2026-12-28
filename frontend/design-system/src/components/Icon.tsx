export type IconName =
  | "chat"
  | "search"
  | "list"
  | "grid"
  | "wallet"
  | "book"
  | "users"
  | "plus"
  | "sun"
  | "moon"
  | "warn"
  | "clock"
  | "calendar"
  | "dot"
  | "check"
  | "logout"
  | "chevron"
  | "chevron-down"
  | "back"
  | "undo"
  | "x"
  | "off"
  | "more"
  | "kebab"
  | "filter"
  | "panel"
  | "pencil"
  | "pin"
  | "user"
  | "lock"
  | "building"
  | "eye"
  | "eye-off"
  /* The side menu of the web, one per screen. */
  | "menu-comandas"
  | "menu-mesas"
  | "menu-cardapio"
  | "menu-clientes"
  | "menu-reservas"
  | "menu-caixa"
  | "menu-promocoes"
  | "menu-usuarios"
  | "menu-perfis"
  | "menu-configuracoes"
  | "menu-estoque"
  | "menu-compras"
  | "menu-dashboard"
  | "menu-ao-vivo"
  | "menu-calendario"
  | "menu-financeiro"
  | "menu-resumo"
  | "menu-relatorios"
  | "menu-importacao"
  | "menu-equipe"
  | "menu-pracas"
  | "menu-cozinha";

/** A dot of radius `r` as a path, for the icons drawn filled. */
const ponto = (x: number, y: number, r: number) =>
  `M${x} ${y - r}a${r} ${r} 0 1 0 0 ${2 * r}a${r} ${r} 0 1 0 0 ${-2 * r}z`;

/** Stroke paths drawn once here so a screen never ships its own SVG: a 24x24 grid, or the 16x16 grid of the prototype's web (`WEB`). */
const PATHS: Record<IconName, string[]> = {
  chat: ["M21 15a2 2 0 0 1-2 2H8l-5 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z"],
  search: ["M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14z", "M21 21l-4.3-4.3"],
  list: ["M8 6h13", "M8 12h13", "M8 18h13", "M3 6h.01", "M3 12h.01", "M3 18h.01"],
  grid: ["M4 4h7v7H4z", "M13 4h7v7h-7z", "M4 13h7v7H4z", "M13 13h7v7h-7z"],
  wallet: ["M3 7a2 2 0 0 1 2-2h13v4", "M3 7v11a2 2 0 0 0 2 2h15V9H5a2 2 0 0 1-2-2z", "M16 14.5h.01"],
  book: ["M4 5a2 2 0 0 1 2-2h14v16H6a2 2 0 0 0-2 2z", "M4 19v-14", "M8 7h8", "M8 11h6"],
  users: [
    "M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8z",
    "M2 21a7 7 0 0 1 14 0",
    "M16 3.2a4 4 0 0 1 0 7.6",
    "M22 21a7 7 0 0 0-4-6.3",
  ],
  plus: ["M12 5v14", "M5 12h14"],
  sun: [
    "M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8z",
    "M12 2v2",
    "M12 20v2",
    "M4.9 4.9l1.4 1.4",
    "M17.7 17.7l1.4 1.4",
    "M2 12h2",
    "M20 12h2",
    "M4.9 19.1l1.4-1.4",
    "M17.7 6.3l1.4-1.4",
  ],
  moon: ["M21 12.8A9 9 0 1 1 11.2 3a7 7 0 0 0 9.8 9.8z"],
  warn: ["M10.3 3.9L1.8 18a2 2 0 0 0 1.7 3h17a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0z", "M12 9v4", "M12 17h.01"],
  clock: ["M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18z", "M12 7v5l3 2"],
  calendar: [
    "M5 5h14a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2z",
    "M8 3v4",
    "M16 3v4",
    "M3 11h18",
  ],
  dot: ["M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8z"],
  check: ["M20 6L9 17l-5-5"],
  chevron: ["M15 6l-6 6 6 6"],
  logout: ["M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4", "M16 17l5-5-5-5", "M21 12H9"],
  "chevron-down": ["M6 9l6 6 6-6"],
  back: ["M15 5l-7 7 7 7"],
  undo: ["M9 14L4 9l5-5", "M4 9h10a6 6 0 0 1 0 12h-3"],
  x: ["M6 6l12 12", "M18 6L6 18"],
  off: [
    "M2 2l20 20",
    "M8.5 16.4a5 5 0 0 1 7 0",
    "M5 12.9a10 10 0 0 1 5-2.6",
    "M19 12.9a10 10 0 0 0-2.5-1.9",
    "M12 20h.01",
  ],
  more: [ponto(5, 12, 1.7), ponto(12, 12, 1.7), ponto(19, 12, 1.7)],
  kebab: [ponto(8, 3.5, 1.2), ponto(8, 8, 1.2), ponto(8, 12.5, 1.2)],
  filter: ["M2 4h12", "M4.5 8h7", "M7 12h2"],
  panel: ["M4 3h8a2 2 0 0 1 2 2v6a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z", "M6 3v10", "M10.5 6.5 9 8l1.5 1.5"],
  pencil: ["M2.5 13.5l.7-3L10.8 3a1.4 1.4 0 0 1 2 2l-7.6 7.6z", "M9.5 4.3l2 2"],
  pin: ["M9.5 2l4.5 4.5-2 .5-2.5 2.5.3 3.2-1 1L6 10l-3.5 3.5", "M6 10 3 7l1-1 3.2.3L9.7 3.8z"],
  user: ["M12 3a4.5 4.5 0 1 0 0 9 4.5 4.5 0 0 0 0-9z", "M4 21c.6-4 3.6-6 8-6s7.4 2 8 6"],
  lock: [
    "M6 11h12a1.5 1.5 0 0 1 1.5 1.5v7A1.5 1.5 0 0 1 18 21H6a1.5 1.5 0 0 1-1.5-1.5v-7A1.5 1.5 0 0 1 6 11z",
    "M8 11V7.5a4 4 0 0 1 8 0V11",
  ],
  building: [
    "M4 9.5 5.5 4h13L20 9.5",
    "M4 9.5a2.7 2.7 0 0 0 5.3 0 2.7 2.7 0 0 0 5.4 0 2.7 2.7 0 0 0 5.3 0",
    "M5.5 13v8h13v-8",
    "M10 21v-5h4v5",
  ],
  eye: ["M2 12s3.6-7 10-7 10 7 10 7-3.6 7-10 7S2 12 2 12z", "M12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6z"],
  "eye-off": [
    "M9.9 5.2A9.6 9.6 0 0 1 12 5c6.4 0 10 7 10 7a17 17 0 0 1-2.6 3.5",
    "M6.5 6.6A16.6 16.6 0 0 0 2 12s3.6 7 10 7a9.7 9.7 0 0 0 5.4-1.6",
    "M9.9 9.9a3 3 0 0 0 4.2 4.2",
    "M3 3l18 18",
  ],
  "menu-comandas": ["M3 4h10", "M3 8h10", "M3 12h6"],
  "menu-mesas": ["M2 6h12", "M4 6v7", "M12 6v7"],
  "menu-cardapio": ["M4 2h8v12H4z", "M6.5 5.5h3", "M6.5 8h3"],
  "menu-clientes": ["M8 13.5S2.5 10 2.5 6A2.8 2.8 0 0 1 8 5.2 2.8 2.8 0 0 1 13.5 6c0 4-5.5 7.5-5.5 7.5Z"],
  "menu-reservas": ["M4.5 2.5h7v11L8 10.8l-3.5 2.7z"],
  "menu-caixa": ["M2 5h12v8H2z", "M2 8h12"],
  "menu-promocoes": ["M2.5 8.5 8 3h5v5l-5.5 5.5z", "M10.5 5.5h.01"],
  "menu-usuarios": ["M8 7.5a2.5 2.5 0 1 0 0-5 2.5 2.5 0 0 0 0 5Z", "M3 13.5c.5-2.5 2.5-3.5 5-3.5s4.5 1 5 3.5"],
  "menu-perfis": ["M4 7h8v6.5H4z", "M5.5 7V5a2.5 2.5 0 0 1 5 0v2"],
  "menu-configuracoes": ["M2 4.5h4", "M9 4.5h5", "M2 11.5h7", "M12 11.5h2", "M6 3v3", "M9 10v3"],
  "menu-estoque": ["M2.5 5 8 2l5.5 3v6L8 14l-5.5-3z", "M2.5 5 8 8l5.5-3", "M8 8v6"],
  "menu-compras": ["M2 3h2l1.5 7h6L13 5H5", "M6.5 13h.01", "M11 13h.01"],
  "menu-dashboard": ["M2.5 2.5h4.5v5.5H2.5z", "M9 2.5h4.5v3H9z", "M9 7.5h4.5v6H9z", "M2.5 9.5h4.5v4H2.5z"],
  "menu-ao-vivo": ["M1.5 8.5h3l2-5.5 3 10 2-4.5h3"],
  "menu-calendario": ["M3 4h10v9.5H3z", "M3 7h10", "M5.5 2.5v3", "M10.5 2.5v3"],
  "menu-financeiro": ["M2 12l4-4 3 3 5-6"],
  "menu-resumo": ["M5.5 3.5h-2v10h9v-10h-2", "M5.5 2.5h5v2.5h-5z", "M5.8 9.3l1.6 1.6 2.9-3"],
  "menu-relatorios": ["M3 13V8", "M8 13V3", "M13 13V6"],
  "menu-importacao": ["M8 2.5v7", "M5 6.7l3 3 3-3", "M2.5 10.5v3h11v-3"],
  "menu-equipe": [
    "M5.5 7a2 2 0 1 0 0-4 2 2 0 0 0 0 4Z",
    "M11 7.5a1.7 1.7 0 1 0 0-3.4",
    "M1.8 13c.3-2 1.8-3 3.7-3s3.4 1 3.7 3",
    "M10.5 10.2c1.6.1 2.9.9 3.2 2.8",
  ],
  "menu-pracas": [
    "M3.5 7h7v5.5a1 1 0 0 1-1 1h-5a1 1 0 0 1-1-1z",
    "M10.5 8.5h3.5",
    "M2.5 7h9",
    "M5.5 2.5v2",
    "M8.5 2.5v2",
  ],
  "menu-cozinha": ["M4.5 9.3A2.8 2.8 0 0 1 4.7 3.8a3.6 3.6 0 0 1 6.6 0 2.8 2.8 0 0 1 .2 5.5v4.2h-7z", "M4.5 11.3h7"],
};

const WEB: ReadonlySet<IconName> = new Set<IconName>([
  "kebab",
  "filter",
  "panel",
  "pencil",
  "pin",
  "menu-comandas",
  "menu-mesas",
  "menu-cardapio",
  "menu-clientes",
  "menu-reservas",
  "menu-caixa",
  "menu-promocoes",
  "menu-usuarios",
  "menu-perfis",
  "menu-configuracoes",
  "menu-estoque",
  "menu-compras",
  "menu-dashboard",
  "menu-ao-vivo",
  "menu-calendario",
  "menu-financeiro",
  "menu-resumo",
  "menu-relatorios",
  "menu-importacao",
  "menu-equipe",
  "menu-pracas",
  "menu-cozinha",
]);

const CHEIOS: ReadonlySet<IconName> = new Set<IconName>(["dot", "more", "kebab"]);

export interface IconProps {
  name: IconName;
  size?: number;
}

/** A decorative icon (`aria-hidden`): the word next to it carries the meaning, an icon never stands alone as the only sign. */
export function Icon({ name, size = 20 }: IconProps) {
  const web = WEB.has(name);
  return (
    <svg
      className="f4-icon"
      width={size}
      height={size}
      viewBox={web ? "0 0 16 16" : "0 0 24 24"}
      fill={CHEIOS.has(name) ? "currentColor" : "none"}
      stroke={name === "more" || name === "kebab" ? "none" : "currentColor"}
      strokeWidth={web ? 1.5 : 2}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      focusable="false"
    >
      {PATHS[name].map((d) => (
        <path key={d} d={d} />
      ))}
    </svg>
  );
}
