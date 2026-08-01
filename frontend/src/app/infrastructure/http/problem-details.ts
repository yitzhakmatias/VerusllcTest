import { HttpErrorResponse } from '@angular/common/http';
import { Observable, throwError } from 'rxjs';
import { AppError, AppErrorKind, FieldError, appError } from '@domain/models/app-error.model';

/**
 * Shape of an RFC 7807 response, matching what the backend's
 * ExceptionHandlingMiddleware and ResultExtensions emit.
 */
interface ProblemDetails {
  readonly title?: string;
  readonly detail?: string;
  readonly status?: number;
  readonly errors?: Record<string, string[]>;
}

/**
 * The single place where HTTP failures become domain errors.
 *
 * Confining this to one function is what keeps HttpErrorResponse out of every
 * service and component: they receive an AppError with a message already fit to
 * show a user, and a field map a form can bind to directly.
 */
export function toAppError(response: HttpErrorResponse): Observable<never> {
  return throwError(() => translate(response));
}

export function translate(response: HttpErrorResponse): AppError {
  // status 0 means the request never reached the server: wrong URL, CORS, or the
  // API is not running. Worth its own message, because "unknown error" sends
  // people hunting in the wrong place.
  if (response.status === 0) {
    return appError(
      'network',
      'Could not reach the API. Check that the backend is running and that its CORS settings allow this origin.',
      [],
      0,
    );
  }

  const problem = (response.error ?? {}) as ProblemDetails;
  const kind = kindFor(response.status);
  const fieldErrors = extractFieldErrors(problem);

  const message =
    problem.detail?.trim() ||
    fieldErrors[0]?.messages[0] ||
    problem.title?.trim() ||
    defaultMessage(kind);

  return appError(kind, message, fieldErrors, response.status);
}

function kindFor(status: number): AppErrorKind {
  switch (status) {
    case 400:
    case 422:
      return 'validation';
    case 401:
    case 403:
      return 'unauthorized';
    case 404:
      return 'notFound';
    case 409:
      return 'conflict';
    default:
      return 'unknown';
  }
}

/**
 * ValidationProblemDetails keys are the property names the server used
 * ("name", "websiteUrl"). They are lowercased on the first character so they
 * line up with the form control names regardless of the server's casing.
 */
function extractFieldErrors(problem: ProblemDetails): FieldError[] {
  if (!problem.errors) {
    return [];
  }

  return Object.entries(problem.errors)
    .filter(([, messages]) => Array.isArray(messages) && messages.length > 0)
    .map(([field, messages]) => ({
      field: camelCase(field),
      messages: messages.filter((message) => typeof message === 'string'),
    }));
}

function camelCase(value: string): string {
  if (value.length === 0) {
    return value;
  }

  return value.charAt(0).toLowerCase() + value.slice(1);
}

function defaultMessage(kind: AppErrorKind): string {
  switch (kind) {
    case 'validation':
      return 'The submitted data was not valid.';
    case 'unauthorized':
      return 'Your session has expired. Please sign in again.';
    case 'notFound':
      return 'The requested item could not be found.';
    case 'conflict':
      return 'That record conflicts with one that already exists.';
    default:
      return 'Something went wrong. Please try again.';
  }
}
