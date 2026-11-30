import type { ReactNode } from "react";
import { useId } from "react";
import { Icon } from "./Icon";

export interface Option<Value extends string> {
  value: Value;
  label: ReactNode;
  detail?: ReactNode;
  disabled?: boolean;
}

export interface OptionListProps<Value extends string> {
  /** The question the options answer; the accessible name of the group. */
  label: string;
  options: readonly Option<Value>[];
  value: Value | null;
  onChange: (value: Value) => void;
}

/** One choice among stacked full-width rows (a reason, a unit): native radios, so the arrows move between them; the chosen one has a ring and a check. */
export function OptionList<Value extends string>({ label, options, value, onChange }: OptionListProps<Value>) {
  const name = useId();
  return (
    <fieldset className="f4-options">
      <legend className="f4-visually-hidden">{label}</legend>
      {options.map((o) => (
        <label key={o.value} className="f4-opt">
          <input
            type="radio"
            name={name}
            value={o.value}
            checked={o.value === value}
            disabled={o.disabled}
            onChange={() => onChange(o.value)}
          />
          <span className="f4-choice-text">
            <span>{o.label}</span>
            {o.detail ? <small>{o.detail}</small> : null}
          </span>
          <Icon name="check" />
        </label>
      ))}
    </fieldset>
  );
}
