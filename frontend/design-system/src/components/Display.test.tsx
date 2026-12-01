import { act, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { formatBRL } from "../format";
import { Avatar } from "./Avatar";
import { EmptyState } from "./EmptyState";
import { Kbd } from "./Kbd";
import { KeyValue, Money } from "./KeyValue";
import { PageHeader } from "./PageHeader";
import { LogItem, LogList, SectionCard } from "./SectionCard";
import { StatCard, StatGrid } from "./StatCard";
import { Tag } from "./Tag";
import { Toast } from "./Toast";

afterEach(() => {
  vi.useRealTimers();
});

describe("PageHeader", () => {
  it("titles the page, with the subtitle and the actions", () => {
    render(
      <PageHeader
        title="Comandas"
        titleId="titulo"
        subtitle="Unidade Centro"
        actions={<button type="button">Nova comanda</button>}
      />,
    );

    expect(screen.getByRole("heading", { level: 1, name: "Comandas" })).toHaveAttribute("id", "titulo");
    expect(screen.getByText("Unidade Centro")).toBeVisible();
    expect(screen.getByRole("button", { name: "Nova comanda" }).parentElement).toHaveClass("f4-page-header-actions");
  });

  it("makes the title itself the place to give the focus back to, only when asked", () => {
    const { rerender } = render(<PageHeader title="Clientes" />);
    const titulo = screen.getByRole("heading", { level: 1, name: "Clientes" });
    expect(titulo).not.toHaveAttribute("tabindex");
    expect(titulo).not.toHaveAttribute("data-foco-reserva");

    rerender(<PageHeader title="Clientes" focusFallback />);
    expect(titulo).toHaveAttribute("data-foco-reserva");
    titulo.focus();
    expect(titulo).toHaveFocus();
  });

  it("can sit one level down and carry a title alone", () => {
    const { container } = render(<PageHeader as="h2" title="Fiado" />);

    expect(screen.getByRole("heading", { level: 2, name: "Fiado" })).toBeVisible();
    expect(container.querySelector("p, .f4-page-header-actions")).toBeNull();
  });
});

describe("StatCard", () => {
  it("shows the label, the value and the note in a named grid", () => {
    const { container } = render(
      <StatGrid label="Resumo">
        <StatCard label="Abertas" value={11} note="2 acima de 90 min" tone="alert" highlight />
        <StatCard label="Em consumo" value="R$ 10,00" />
      </StatGrid>,
    );

    expect(screen.getByRole("region", { name: "Resumo" })).toHaveTextContent("Abertas112 acima de 90 min");
    const [primeiro, segundo] = container.querySelectorAll(".f4-stat");
    expect(primeiro).toHaveAttribute("data-tone", "alert");
    expect(primeiro).toHaveAttribute("data-highlight", "true");
    expect(segundo).not.toHaveAttribute("data-highlight");
    expect(segundo?.querySelector(".f4-stat-note")).toBeNull();
  });
});

describe("EmptyState", () => {
  it("says what is missing and offers the way out", () => {
    const { container, rerender } = render(
      <EmptyState title="Nada encontrado" action={<button type="button">Limpar filtros</button>}>
        Nenhuma comanda neste filtro.
      </EmptyState>,
    );
    expect(screen.getByRole("heading", { name: "Nada encontrado" })).toBeVisible();
    expect(screen.getByText("Nenhuma comanda neste filtro.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Limpar filtros" })).toBeVisible();
    expect(container.firstChild).not.toHaveAttribute("data-plain");

    rerender(<EmptyState title="Vazio" plain />);
    expect(container.firstChild).toHaveAttribute("data-plain", "true");
    expect(container.querySelector("p")).toBeNull();
  });
});

describe("Avatar, Tag and Kbd", () => {
  it.each([
    ["Marina Rocha", "MR"],
    ["ana de souza lima", "AL"],
    ["  Zé  ", "Z"],
    ["", ""],
  ])("draws the initials of %j without being read aloud", (nome, esperado) => {
    const { container } = render(<Avatar name={nome} />);

    expect(container.firstChild).toHaveTextContent(esperado, { normalizeWhitespace: true });
    expect(container.firstChild).toHaveAttribute("aria-hidden", "true");
  });

  it.each([
    ["Bolinho de bacalhau (6)", "BO"],
    ["Cerveja 600ml", "CE"],
    ["água com gás", "ÁG"],
    [" X ", "X"],
    ["", ""],
  ])("draws a thing, %j, by the first two letters of its name", (nome, esperado) => {
    const { container } = render(<Avatar name={nome} square />);

    expect(container.firstChild?.textContent).toBe(esperado);
  });

  it("takes a size and the square form", () => {
    const { container } = render(<Avatar name="Chopp" size="lg" square />);

    expect(container.firstChild).toHaveAttribute("data-size", "lg");
    expect(container.firstChild).toHaveAttribute("data-square", "true");
  });

  it("writes a tag in words and a key as a key", () => {
    const { container } = render(
      <>
        <Tag tone="accent">Você</Tag>
        <Kbd aria-hidden="true" className="extra">
          N
        </Kbd>
      </>,
    );

    expect(screen.getByText("Você")).toHaveAttribute("data-tone", "accent");
    expect(container.querySelector("kbd")).toHaveClass("f4-kbd", "extra");
    expect(container.querySelector("kbd")).toHaveAttribute("aria-hidden", "true");
  });
});

describe("SectionCard and LogList", () => {
  it("is a region named by its heading, with a list of lines", () => {
    render(
      <SectionCard
        title="Extrato do fiado"
        description="Do mais novo ao mais antigo"
        actions={<button type="button">Receber</button>}
      >
        <LogList label="Lançamentos">
          <LogItem title="Lançado na comanda" detail="21/11" end="R$ 120,00" />
          <LogItem title="Pagamento" />
        </LogList>
      </SectionCard>,
    );

    expect(screen.getByRole("region", { name: "Extrato do fiado" })).toHaveTextContent("Do mais novo ao mais antigo");
    expect(screen.getByRole("heading", { level: 3 })).toBeVisible();
    expect(screen.getByRole("button", { name: "Receber" })).toBeVisible();
    const linhas = screen.getByRole("list", { name: "Lançamentos" }).querySelectorAll("li");
    expect(linhas[0]).toHaveTextContent("Lançado na comanda21/11R$ 120,00");
    expect(linhas[1]?.querySelector("small")).toBeNull();
  });

  it("needs only a title", () => {
    const { container } = render(<SectionCard title="Observações" />);

    expect(container.querySelector("p, button")).toBeNull();
  });
});

describe("KeyValue and Money", () => {
  it("pairs names and values", () => {
    render(<KeyValue items={[{ label: "Fundo", value: "R$ 100,00" }]} />);

    expect(screen.getByRole("term")).toHaveTextContent("Fundo");
    expect(screen.getByRole("definition")).toHaveTextContent("R$ 100,00");
  });

  it.each([1250, -500, 0, 123456789])("reads %d cents exactly as the formatted amount", (centavos) => {
    const { container } = render(<Money cents={centavos} />);

    expect(container.firstChild?.textContent).toBe(formatBRL(centavos));
    expect(container.querySelector("small")?.textContent).toContain("R$");
    expect(container.firstChild).not.toHaveAttribute("data-size");
  });

  it("has the big form of a card total", () => {
    const { container } = render(<Money cents={100} size="total" />);

    expect(container.firstChild).toHaveAttribute("data-size", "total");
  });
});

describe("Toast", () => {
  it("says what happened and leaves after its time, restarting with a new message", async () => {
    vi.useFakeTimers();
    const sair = vi.fn();
    const { rerender } = render(<Toast message="Pagamento recebido" onExpire={sair} />);
    const regiao = screen.getByRole("status");
    expect(regiao).toHaveTextContent("Pagamento recebido");

    await act(async () => {
      await vi.advanceTimersByTimeAsync(2000);
    });
    rerender(<Toast message="Conta fechada" onExpire={sair} />);
    // The same live region says the new message: a region mounted with its text may go unannounced.
    expect(screen.getByRole("status")).toBe(regiao);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(2000);
    });
    expect(sair).not.toHaveBeenCalled();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(700);
    });

    expect(sair).toHaveBeenCalledTimes(1);
  });
});
