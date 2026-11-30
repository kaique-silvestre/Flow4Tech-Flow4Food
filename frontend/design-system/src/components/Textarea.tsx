import type { Ref, TextareaHTMLAttributes } from "react";
import { useId } from "react";
import { describedBy, Field, type FieldProps } from "./Field";

export interface TextareaProps extends Omit<TextareaHTMLAttributes<HTMLTextAreaElement>, "id">, FieldProps {
  ref?: Ref<HTMLTextAreaElement> | undefined;
}

/** A labelled text of several lines. */
export function Textarea({ label, hint, error, className, ref, ...rest }: TextareaProps) {
  const id = useId();
  return (
    <Field id={id} label={label} hint={hint} error={error} className={className}>
      <textarea
        {...rest}
        ref={ref}
        id={id}
        className="f4-input"
        aria-invalid={error ? true : undefined}
        aria-describedby={describedBy(id, { error, hint }, rest["aria-describedby"])}
      />
    </Field>
  );
}
