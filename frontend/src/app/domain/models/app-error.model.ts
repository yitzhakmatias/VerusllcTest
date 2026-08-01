/**
 * Transport-agnostic error model.
 *
 * Components never see an HttpErrorResponse. The HTTP adapter translates status
 * codes and RFC 7807 ProblemDetails bodies into this shape, which is what lets a
 * form show a per-field message without knowing anything about HTTP.
 */
export type AppErrorKind =
  | 'validation'
  | 'notFound'
  | 'conflict'
  | 'unauthorized'
  | 'network'
  | 'unknown';

export interface FieldError {
  readonly field: string;
  readonly messages: readonly string[];
}

export interface AppError {
  readonly kind: AppErrorKind;
  readonly message: string;
  /** Populated for validation failures so a form can highlight the offending inputs. */
  readonly fieldErrors: readonly FieldError[];
  readonly status?: number;
}

export function appError(
  kind: AppErrorKind,
  message: string,
  fieldErrors: readonly FieldError[] = [],
  status?: number,
): AppError {
  return { kind, message, fieldErrors, status };
}

/** Looks up the first message for a field, for inline display next to an input. */
export function messageForField(error: AppError | null, field: string): string | null {
  if (!error) {
    return null;
  }

  const match = error.fieldErrors.find(
    (candidate) => candidate.field.toLowerCase() === field.toLowerCase(),
  );

  return match?.messages[0] ?? null;
}
