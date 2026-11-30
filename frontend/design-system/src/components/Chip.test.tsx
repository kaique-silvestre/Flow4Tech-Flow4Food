import { join } from "node:path";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { folha } from "../test-utils";
import { Chip } from "./Chip";

describe("Chip", () => {
  it("announces selection with aria-pressed and toggles on click", async () => {
    const onClick = vi.fn();
    const { rerender } = render(<Chip onClick={onClick}>Mesa 12</Chip>);
    const chip = screen.getByRole("button", { name: "Mesa 12" });
    expect(chip).toHaveAttribute("aria-pressed", "false");
    await userEvent.click(chip);
    expect(onClick).toHaveBeenCalledTimes(1);

    rerender(
      <Chip selected onClick={onClick}>
        Mesa 12
      </Chip>,
    );
    expect(screen.getByRole("button", { name: "Mesa 12" })).toHaveAttribute("aria-pressed", "true");
  });

  it("is operable with the keyboard", async () => {
    const onClick = vi.fn();
    render(<Chip onClick={onClick}>Mesa 3</Chip>);

    await userEvent.tab();
    expect(screen.getByRole("button", { name: "Mesa 3" })).toHaveFocus();
    await userEvent.keyboard(" ");

    expect(onClick).toHaveBeenCalledTimes(1);
  });

  it("ignores clicks when disabled or loading, and marks error", async () => {
    const onClick = vi.fn();
    const { rerender } = render(
      <Chip disabled onClick={onClick}>
        Mesa 1
      </Chip>,
    );
    await userEvent.click(screen.getByRole("button", { name: "Mesa 1" }));
    rerender(
      <Chip loading onClick={onClick}>
        Mesa 1
      </Chip>,
    );
    await userEvent.click(screen.getByRole("button", { name: "Mesa 1" }));
    expect(screen.getByRole("button", { name: "Mesa 1" })).toHaveAttribute("aria-busy", "true");
    expect(onClick).not.toHaveBeenCalled();

    rerender(
      <Chip error onClick={onClick}>
        Mesa 1
      </Chip>,
    );
    expect(screen.getByRole("button", { name: "Mesa 1" })).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByRole("button", { name: "Mesa 1" })).toHaveAttribute("data-state", "error");
  });

  it("shows a count after the label and reads it aloud as the same words", () => {
    render(<Chip count={9}>Abertas</Chip>);

    const chip = screen.getByRole("button", { name: "Abertas 9" });
    expect(chip).toHaveAccessibleName("Abertas 9");
    expect(chip).not.toHaveAttribute("aria-label");
  });

  it("keeps the label alone when there is no count", () => {
    render(<Chip>Todas</Chip>);

    expect(screen.getByRole("button", { name: "Todas" })).toBeVisible();
  });

  it("gives whatever is inside a pressed chip its color, so a quiet price stays readable on the accent fill", () => {
    const css = folha(join(import.meta.dirname, "..", "styles.css"));

    expect(css).toMatch(/\.f4-chip\[aria-pressed="true"\] \* \{\s*color: inherit;/);
    // The hover fill never replaces the fill of a pressed chip.
    expect(css).toMatch(/\.f4-chip\[aria-pressed="false"\]:hover:not\(:disabled\)/);
  });

  it("frames a pressed chip in ink on the web, where its fill is the white of a sheet", () => {
    const css = folha(join(import.meta.dirname, "..", "styles.css"));

    expect(css).toMatch(
      /@media \(min-width: 500px\) \{.*\.f4-chip\[aria-pressed="true"\] \{[^}]*border-color: var\(--f4-ink\);\s*box-shadow: inset 0 0 0 1px var\(--f4-ink\);/s,
    );
  });
});
