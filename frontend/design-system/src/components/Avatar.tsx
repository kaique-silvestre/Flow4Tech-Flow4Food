export interface AvatarProps {
  name: string;
  /** 28, 34 or 44px. */
  size?: "sm" | "md" | "lg";
  /** A thing (a product, a customer record) instead of a person signed in. */
  square?: boolean;
}

/** The first letters of the first and the last word. */
function iniciais(nome: string): string {
  const palavras = nome.trim().split(/\s+/).filter(Boolean);
  const escolhidas = palavras.length > 1 ? [palavras[0], palavras.at(-1)] : palavras;
  return escolhidas
    .map((p) => (p ? [...p][0] : ""))
    .join("")
    .toLocaleUpperCase("pt-BR");
}

/** Decorative: the name is always written beside it. */
export function Avatar({ name, size = "sm", square = false }: AvatarProps) {
  return (
    <span className="f4-avatar" data-size={size} data-square={square || undefined} aria-hidden="true">
      {iniciais(name)}
    </span>
  );
}
