export interface AvatarProps {
  name: string;
  /** 28, 34 or 44px. */
  size?: "sm" | "md" | "lg";
  /** A thing (a product) instead of a person: it is drawn square, with the first two letters of its name. */
  square?: boolean;
}

/** A person: the first letters of the first and the last word. */
function iniciais(nome: string): string {
  const palavras = nome.trim().split(/\s+/).filter(Boolean);
  const escolhidas = palavras.length > 1 ? [palavras[0], palavras.at(-1)] : palavras;
  return escolhidas.map((p) => (p ? [...p][0] : "")).join("");
}

/** A thing: its first two letters. The last word of a product is often a size or a count ("Bolinho de bacalhau (6)"). */
const comeco = (nome: string) => [...nome.trim()].slice(0, 2).join("");

/** Decorative: the name is always written beside it. */
export function Avatar({ name, size = "sm", square = false }: AvatarProps) {
  return (
    <span className="f4-avatar" data-size={size} data-square={square || undefined} aria-hidden="true">
      {(square ? comeco : iniciais)(name).toLocaleUpperCase("pt-BR")}
    </span>
  );
}
