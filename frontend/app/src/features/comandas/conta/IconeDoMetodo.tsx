/** The pictures of the method tiles (prototype `.mtile`): decorative, the name beside each says what it is, and a method the app does not know gets the plain card. */
const DESENHOS = {
  dinheiro: "M2 4.5h12v7H2zM9.7 8a1.7 1.7 0 1 1-3.4 0 1.7 1.7 0 0 1 3.4 0",
  pix: "M8 1.8 14.2 8 8 14.2 1.8 8z",
  debito: "M2 3.5h12v9H2zM4.2 10.2h3",
  cartao: "M2 3.5h12v9H2zM2 6.8h12",
};

export function IconeDoMetodo({ nome, dinheiro }: { nome: string; dinheiro: boolean }) {
  const tipo = dinheiro ? "dinheiro" : /^pix/i.test(nome) ? "pix" : /^d[eé]b/i.test(nome) ? "debito" : "cartao";
  return (
    <svg
      width={20}
      height={20}
      viewBox="0 0 16 16"
      fill="none"
      stroke="currentColor"
      strokeWidth={1.6}
      strokeLinejoin="round"
      aria-hidden="true"
    >
      <path d={DESENHOS[tipo]} />
    </svg>
  );
}
