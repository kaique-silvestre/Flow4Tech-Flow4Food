import type { InputHTMLAttributes, ReactNode, Ref } from "react";
import { useId } from "react";
import { describedBy, Field, type FieldProps } from "./Field";

export interface TextFieldProps extends Omit<InputHTMLAttributes<HTMLInputElement>, "id">, FieldProps {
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
