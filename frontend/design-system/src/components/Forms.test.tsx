import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { Checkbox, Radio, RadioCard } from "./Choice";
import { OptionList } from "./OptionList";
import { SegmentedControl } from "./SegmentedControl";
import { Select } from "./Select";
import { Textarea } from "./Textarea";

describe("Select", () => {
  it("is a labelled native select with its help and refusal linked", async () => {
    const mudar = vi.fn();
    render(
      <Select label="Forma" hint="Como o cliente pagou." error="Escolha a forma." defaultValue="" onChange={mudar}>
        <option value="">Escolha</option>
        <option value="pix">Pix</option>
      </Select>,
    );

    const campo = screen.getByRole("combobox", { name: "Forma" });
    expect(campo).toHaveAccessibleDescription("Escolha a forma. Como o cliente pagou.");
    expect(campo).toHaveAttribute("aria-invalid", "true");
    await userEvent.selectOptions(campo, "pix");
    expect(mudar).toHaveBeenCalled();
  });

  it("can hide its label and be small, in a toolbar", () => {
    render(<Select label="Ordenar" hideLabel size="sm" />);

    expect(screen.getByRole("combobox", { name: "Ordenar" })).not.toHaveAttribute("aria-invalid");
    expect(screen.getByText("Ordenar")).toHaveClass("f4-visually-hidden");
    expect(document.querySelector(".f4-select")).toHaveAttribute("data-size", "sm");
  });
});

describe("Textarea", () => {
  it("is a labelled field of several lines", async () => {
    const { rerender } = render(<Textarea label="Observação" hint="Opcional." />);
    const campo = screen.getByRole("textbox", { name: "Observação" });
    await userEvent.type(campo, "sem gelo{Enter}copo alto");
    expect(campo).toHaveValue("sem gelo\ncopo alto");
    expect(campo).toHaveAccessibleDescription("Opcional.");

    rerender(<Textarea label="Observação" error="Texto longo demais." />);
    expect(campo).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByRole("alert")).toHaveTextContent("Texto longo demais.");
  });
});

describe("Checkbox, Radio and RadioCard", () => {
  it("name the control by its label and describe it by the second line", async () => {
    render(
      <>
        <Checkbox label="É uma reserva" description="Pede o horário." />
        <Radio label="O dia todo" name="h" />
        <RadioCard label="Pontual" description="Um dia ou um período." name="v" className="extra" />
      </>,
    );

    const caixa = screen.getByRole("checkbox", { name: "É uma reserva" });
    expect(caixa).toHaveAccessibleDescription("Pede o horário.");
    await userEvent.click(screen.getByText("É uma reserva"));
    expect(caixa).toBeChecked();
    await userEvent.click(screen.getByRole("radio", { name: "O dia todo" }));
    expect(screen.getByRole("radio", { name: "O dia todo" })).toBeChecked();
    const cartao = screen.getByRole("radio", { name: "Pontual" });
    expect(cartao.closest("label")).toHaveClass("f4-choice", "f4-radio-card", "extra");
  });
});

function Motivos() {
  const [motivo, setMotivo] = useState<"desistiu" | "erro" | "falta" | null>(null);
  return (
    <OptionList
      label="Motivo"
      value={motivo}
      onChange={setMotivo}
      options={[
        { value: "desistiu", label: "Cliente desistiu" },
        { value: "erro", label: "Erro de lançamento", detail: "Lançado em dobro" },
        { value: "falta", label: "Produto em falta", disabled: true },
      ]}
    />
  );
}

describe("OptionList", () => {
  it("is one named group of radios where one is chosen", async () => {
    render(<Motivos />);
    expect(screen.getByRole("group", { name: "Motivo" })).toBeVisible();
    expect(screen.getByRole("radio", { name: /Produto em falta/ })).toBeDisabled();

    await userEvent.click(screen.getByText("Erro de lançamento"));
    expect(screen.getByRole("radio", { name: /Erro de lançamento/ })).toBeChecked();
    await userEvent.click(screen.getByText("Cliente desistiu"));

    expect(screen.getByRole("radio", { name: /Cliente desistiu/ })).toBeChecked();
    expect(screen.getByRole("radio", { name: /Erro de lançamento/ })).not.toBeChecked();
  });
});

describe("SegmentedControl", () => {
  it("presses one of the views and tells the caller", async () => {
    const mudar = vi.fn();
    render(
      <SegmentedControl
        label="Visualização"
        value="cartoes"
        onChange={mudar}
        options={[
          { value: "cartoes", label: "Cartões" },
          { value: "tabela", label: "Tabela" },
        ]}
      />,
    );

    expect(screen.getByRole("group", { name: "Visualização" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Cartões" })).toHaveAttribute("aria-pressed", "true");
    await userEvent.click(screen.getByRole("button", { name: "Tabela" }));

    expect(mudar).toHaveBeenCalledWith("tabela");
  });
});
