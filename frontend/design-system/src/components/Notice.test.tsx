import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { Notice, Skeleton } from "./Notice";

describe("Notice", () => {
  it("announces an error at once and says it in words", () => {
    render(
      <Notice tone="error" title="Não deu certo" action={<button type="button">Tentar novamente</button>}>
        Sem conexão.
      </Notice>,
    );

    expect(screen.getByRole("alert")).toHaveTextContent("Não deu certo");
    expect(screen.getByRole("alert")).toHaveTextContent("Sem conexão.");
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
  });

  it("announces warnings and information politely", () => {
    const { rerender } = render(<Notice tone="warning">Muitas tentativas.</Notice>);
    expect(screen.getByRole("status")).toHaveTextContent("Muitas tentativas.");
    expect(screen.getByRole("status")).toHaveAttribute("data-tone", "warning");

    rerender(<Notice tone="info">Verificação necessária.</Notice>);
    expect(screen.getByRole("status")).toHaveAttribute("data-tone", "info");
  });
});

describe("Skeleton", () => {
  it("shows placeholder rows and says it is loading", () => {
    const { container } = render(<Skeleton rows={4} label="Carregando comandas" />);

    expect(screen.getByRole("status", { name: "Carregando comandas" })).toHaveAttribute("aria-busy", "true");
    expect(container.querySelectorAll(".f4-skeleton")).toHaveLength(4);
  });
});

describe("Notice as one button", () => {
  it("opens what it is about, with the icon, the title and the word that says so", async () => {
    const abrir = vi.fn();
    render(
      <Notice tone="warning" title="Sem conexão" icon="off" action="Ver" onClick={abrir} expanded={false}>
        Você pode seguir lançando.
      </Notice>,
    );

    const botao = screen.getByRole("button", { name: /Sem conexão.*Você pode seguir lançando.*Ver/ });
    expect(screen.getByRole("status")).toContainElement(botao);
    expect(botao).toHaveAttribute("aria-expanded", "false");
    expect(botao.querySelector("svg")).toHaveAttribute("aria-hidden", "true");
    await userEvent.click(botao);

    expect(abrir).toHaveBeenCalledTimes(1);
  });

  it("still alerts when it is an error, without title or action", () => {
    render(
      <Notice tone="error" onClick={() => undefined}>
        Duas ações não foram enviadas.
      </Notice>,
    );

    expect(screen.getByRole("alert")).toContainElement(screen.getByRole("button"));
  });
});

describe("Skeleton cards", () => {
  it("draws one card of four bars per row asked, announced once", () => {
    const { container } = render(<Skeleton variant="card" rows={2} label="Carregando comandas" />);

    expect(screen.getByRole("status", { name: "Carregando comandas" })).toHaveClass("f4-skeleton-grid");
    expect(container.querySelectorAll(".f4-skeleton-card")).toHaveLength(2);
    expect(container.querySelectorAll(".f4-skeleton-card .f4-skeleton")).toHaveLength(8);
  });
});
