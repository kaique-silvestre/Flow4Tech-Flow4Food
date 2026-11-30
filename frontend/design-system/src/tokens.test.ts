import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { CORTE_COMPUTADOR, CORTE_COMPUTADOR_PLENO, CORTE_TABLET } from "./faixa";
import { folha } from "./test-utils";
import { colorTokens, density, motionTokens, radiusTokens, spacePx, spaceTokens, touch } from "./tokens";

const css = folha(join(import.meta.dirname, "styles.css"));
const light = css.slice(css.indexOf(":root {"), css.indexOf(':root[data-theme="dark"]'));
const dark = css.slice(css.indexOf(':root[data-theme="dark"]'), css.indexOf("@media (prefers-color-scheme: dark)"));

describe("design tokens", () => {
  it("declares every color token in light mode as OKLCH", () => {
    for (const name of colorTokens) {
      expect(light, `--f4-${name} (light)`).toMatch(new RegExp(`--f4-${name}: oklch\\(`));
    }
  });

  it("redefines the surfaces, ink, accent and statuses for dark mode", () => {
    for (const name of [
      "bg",
      "surface",
      "ink",
      "ink-muted",
      "accent",
      "accent-ink",
      "border",
      "success",
      "warning",
      "error",
      "scrim",
    ]) {
      expect(dark, `--f4-${name} (dark)`).toMatch(new RegExp(`--f4-${name}: oklch\\(`));
    }
  });

  it("redefines the same colors in the forced and in the system dark theme, with the prototype values", () => {
    const blocos = [...css.matchAll(/:root(?:\[data-theme="dark"\]|:not\(\[data-theme="light"\]\)) \{([^}]*)\}/g)].map(
      (m) => (m[1] as string).split("\n").map((linha) => linha.trim()),
    );
    expect(blocos).toHaveLength(2);
    expect(blocos[0]?.filter(Boolean)).toEqual(blocos[1]?.filter(Boolean));
    for (const declaracao of [
      "--f4-surface-2: oklch(0.26 0.056 263);",
      "--f4-ink-faint: oklch(0.615 0.025 263);",
      "--f4-success-soft: oklch(0.249 0.03 169);",
      "--f4-warning-ink: oklch(0.774 0.13 81);",
      "--f4-warning-soft: oklch(0.259 0.031 88);",
      "--f4-error-soft: oklch(0.239 0.035 354);",
      "--f4-info: oklch(0.708 0.021 263);",
    ]) {
      expect(blocos[0]).toContain(declaracao);
    }
  });

  // An undefined var() makes the whole declaration invalid with no warning: a window lost its max-height that way (F4-0173).
  it("uses only tokens that exist, in every stylesheet of the front", () => {
    const frente = join(import.meta.dirname, "..", "..");
    const folhas = ["design-system/src", "app/src"].flatMap((pasta) =>
      readdirSync(join(frente, pasta), { recursive: true, encoding: "utf8" })
        .filter((f) => f.endsWith(".css"))
        .map((f) => join(frente, pasta, f)),
    );
    expect(folhas.length).toBeGreaterThan(1);
    const conteudos = folhas.map((f) => [f, readFileSync(f, "utf8")] as const);
    const existentes = new Set(
      conteudos.flatMap(([, texto]) => [...texto.matchAll(/(--f4-[\w-]+)\s*:/g)].map((m) => m[1] as string)),
    );
    const inexistentes = conteudos.flatMap(([f, texto]) =>
      [...texto.matchAll(/var\(\s*(--f4-[\w-]+)/g)]
        .map((m) => m[1] as string)
        .filter((token) => !existentes.has(token))
        .map((token) => `${f}: ${token}`),
    );

    expect(inexistentes).toEqual([]);
  });

  it("declares the control heights of touch on the root and the web ones only with a fine pointer from the tablet cut", () => {
    const base = light.slice(0, light.indexOf("\n}"));
    const media = `@media (min-width: ${CORTE_TABLET}px) and (pointer: fine) {`;
    const web = css.slice(css.indexOf(media), css.indexOf("\n}", css.indexOf(media)));
    expect(web).toContain(":root {");
    for (const [nome, [toque, comMouse]] of Object.entries(density)) {
      expect(base, `${nome} (touch)`).toContain(`--f4-${nome}: ${toque}px;`);
      expect(web, `${nome} (web)`).toContain(`--f4-${nome}: ${comMouse}px;`);
    }
  });

  it("changes the type to the web scale from the tablet cut, whatever the pointer", () => {
    const media = `@media (min-width: ${CORTE_TABLET}px) {\n  :root {`;
    const inicio = css.indexOf(media);
    expect(inicio).toBeGreaterThan(-1);
    const web = css.slice(inicio, css.indexOf("\n}", inicio));
    expect(web).toContain("--f4-text-body: 0.875rem;");
    expect(web).toContain("--f4-text-screen-title: 1.75rem;");
    expect(web).not.toContain("--f4-btn-h:");
    expect(css).toContain("-webkit-font-smoothing: antialiased");
  });

  it("cuts the width only at the constants of the bands", () => {
    const cortes = [...css.matchAll(/@media[^{]*?\((?:min|max)-width: ([\d.]+)px\)/g)].map((m) => Number(m[1]));
    expect(cortes.length).toBeGreaterThan(0);
    for (const corte of cortes) {
      expect([CORTE_TABLET, CORTE_COMPUTADOR, CORTE_COMPUTADOR_PLENO]).toContain(corte);
    }
  });

  it("follows the system dark theme unless the light theme is forced", () => {
    expect(css).toContain("@media (prefers-color-scheme: dark)");
    expect(css).toContain(':root:not([data-theme="light"])');
  });

  it("declares the space, radius and motion scales with stable names", () => {
    for (const n of spaceTokens) {
      expect(css).toContain(`--f4-space-${n}: ${spacePx[n]}px`);
    }
    for (const n of radiusTokens) {
      expect(css).toMatch(new RegExp(`--f4-radius-${n}: \\d+px`));
    }
    for (const n of motionTokens) {
      expect(css).toMatch(new RegExp(`--f4-motion-${n}:`));
    }
    expect(css).toContain("cubic-bezier(0.16, 1, 0.3, 1)");
  });

  it("self-hosts the font and never asks a font service at runtime", () => {
    expect(css).toContain("@fontsource-variable/geist");
    expect(css).not.toMatch(/fonts\.(googleapis|gstatic)\.com/);
  });

  it("keeps the touch minimums of the design", () => {
    expect(touch).toEqual({ target: 44, primary: 52, key: 62 });
    expect(density["btn-h"][0]).toBe(touch.primary);
    expect(density["hit-h"][0]).toBe(touch.target);
    expect(css).toMatch(/\.f4-key \{[^}]*min-height: 62px/s);
    expect(css).toMatch(/\.f4-btn \{[^}]*min-height: var\(--f4-btn-h\)/s);
  });
});
