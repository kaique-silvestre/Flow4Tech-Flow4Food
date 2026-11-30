import type { Ref, SelectHTMLAttributes } from "react";
import { useId } from "react";
import { describedBy, Field, type FieldProps } from "./Field";
import { Icon } from "./Icon";

export interface SelectProps extends Omit<SelectHTMLAttributes<HTMLSelectElement>, "id" | "size">, FieldProps {
  /** The label is the accessible name only (a filter in a toolbar). */
  hideLabel?: boolean;
  /** `sm` for a toolbar. */
  size?: "md" | "sm";
  ref?: Ref<HTMLSelectElement> | undefined;
}

/** The native select with the design's frame: the phone keeps its own picker. The `<option>`s are the children. */
export function Select({ label, hint, error, hideLabel = false, size, className, ref, ...rest }: SelectProps) {
  const id = useId();
  return (
    <Field
      id={id}
      label={label}
      hint={hint}
      error={error}
      hideLabel={hideLabel}
      {...(size ? { size } : {})}
      className={["f4-select", className].filter(Boolean).join(" ")}
    >
      <select
        {...rest}
        ref={ref}
        id={id}
        className="f4-input"
        aria-invalid={error ? true : undefined}
        aria-describedby={describedBy(id, { error, hint }, rest["aria-describedby"])}
      />
      <Icon name="chevron-down" size={16} />
    </Field>
  );
}
