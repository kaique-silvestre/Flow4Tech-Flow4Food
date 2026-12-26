import type { InputHTMLAttributes, ReactNode, Ref } from "react";
import { useId } from "react";
import { describedBy, Field, type FieldProps } from "./Field";

export interface TextFieldProps extends Omit<InputHTMLAttributes<HTMLInputElement>, "id">, FieldProps {
  /** A decorative icon at the start of the field; the label still names it. */
  leading?: ReactNode;
  /** An action inside the field (show password); it keeps a touch target. */
  trailing?: ReactNode;
  /** A request that uses this field is in flight. */
  loading?: boolean;
  ref?: Ref<HTMLInputElement> | undefined;
}

/** A labelled input, 48px high on touch and 34px with a mouse. */
export function TextField({
  label,
  hint,
  error,
  leading,
  trailing,
  loading = false,
  className,
  disabled,
  ref,
  ...rest
}: TextFieldProps) {
  const id = useId();
  return (
    <Field id={id} label={label} hint={hint} error={error} loading={loading} className={className}>
      {leading ? <span className="f4-field-leading">{leading}</span> : null}
      <input
        {...rest}
        ref={ref}
        id={id}
        className="f4-input"
        disabled={disabled || loading}
        aria-invalid={error ? true : undefined}
        aria-describedby={describedBy(id, { error, hint }, rest["aria-describedby"])}
        aria-busy={loading || undefined}
      />
      {trailing ? <span className="f4-field-trailing">{trailing}</span> : null}
    </Field>
  );
}
