import type { InputHTMLAttributes, ReactNode, Ref } from "react";
import { useId } from "react";

export interface ChoiceProps extends Omit<InputHTMLAttributes<HTMLInputElement>, "id" | "type"> {
  /** The accessible name. */
  label: ReactNode;
  /** A second line under the name, read as its description. */
  description?: ReactNode;
  ref?: Ref<HTMLInputElement> | undefined;
}

function Choice({ type, label, description, className, ref, ...rest }: ChoiceProps & { type: "checkbox" | "radio" }) {
  const id = useId();
  return (
    <label className={["f4-choice", className].filter(Boolean).join(" ")}>
      <input
        {...rest}
        ref={ref}
        type={type}
        aria-labelledby={`${id}-name`}
        aria-describedby={description ? `${id}-desc` : rest["aria-describedby"]}
      />
      <span className="f4-choice-text">
        <span id={`${id}-name`} className="f4-choice-label">
          {label}
        </span>
        {description ? <small id={`${id}-desc`}>{description}</small> : null}
      </span>
    </label>
  );
}

export function Checkbox(props: ChoiceProps) {
  return <Choice {...props} type="checkbox" />;
}

export function Radio(props: ChoiceProps) {
  return <Choice {...props} type="radio" />;
}

/** A radio drawn as a card, for the two or three ways of one decision ("Pontual", "Recorrente"). */
export function RadioCard({ className, ...props }: ChoiceProps) {
  return <Choice {...props} type="radio" className={["f4-radio-card", className].filter(Boolean).join(" ")} />;
}
