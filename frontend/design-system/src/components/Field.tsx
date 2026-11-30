import type { ReactNode } from "react";

export interface FieldProps {
  label: string;
  /** Help under the field (what to type, where it is saved). */
  hint?: string | undefined;
  /** A refusal for THIS field: shown under it, linked to it, and outlines it. */
  error?: string | undefined;
}

/** What a control inside a `Field` says about itself: the error and the help, linked to it. */
export function describedBy(
  id: string,
  { error, hint }: Pick<FieldProps, "error" | "hint">,
  extra?: string | undefined,
): string | undefined {
  return [error ? `${id}-error` : null, hint ? `${id}-hint` : null, extra].filter(Boolean).join(" ") || undefined;
}

/** The frame the text field, the select and the textarea share: label above (never a placeholder as the label), the control, then hint and error. */
export function Field({
  id,
  label,
  hint,
  error,
  loading = false,
  hideLabel = false,
  size,
  className,
  children,
}: FieldProps & {
  id: string;
  loading?: boolean;
  hideLabel?: boolean;
  size?: "md" | "sm";
  className?: string | undefined;
  children: ReactNode;
}) {
  return (
    <div
      className={["f4-field", className].filter(Boolean).join(" ")}
      data-state={error ? "error" : loading ? "loading" : "default"}
      data-size={size === "sm" ? size : undefined}
    >
      <label htmlFor={id} className={hideLabel ? "f4-visually-hidden" : "f4-field-label"}>
        {label}
      </label>
      <div className="f4-field-control">{children}</div>
      {hint ? (
        <p id={`${id}-hint`} className="f4-field-hint">
          {hint}
        </p>
      ) : null}
      {error ? (
        <p id={`${id}-error`} role="alert" className="f4-field-error">
          {error}
        </p>
      ) : null}
    </div>
  );
}
