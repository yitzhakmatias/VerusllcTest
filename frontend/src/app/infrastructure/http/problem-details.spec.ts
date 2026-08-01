import { HttpErrorResponse } from '@angular/common/http';
import { messageForField } from '@domain/models/app-error.model';
import { translate } from './problem-details';

function response(status: number, body: unknown): HttpErrorResponse {
  return new HttpErrorResponse({ status, error: body, url: 'http://localhost:5000/api/companies' });
}

describe('problem-details translation', () => {
  it('maps status 0 to a network error with actionable wording', () => {
    // "unknown error" would send someone looking in the wrong place; status 0
    // almost always means the API is not running or CORS blocked the call.
    const error = translate(response(0, null));

    expect(error.kind).toBe('network');
    expect(error.message).toContain('Could not reach the API');
  });

  it('maps 400 to a validation error', () => {
    const error = translate(
      response(400, { title: 'Validation failed', detail: 'One or more fields failed validation.' }),
    );

    expect(error.kind).toBe('validation');
    expect(error.message).toBe('One or more fields failed validation.');
  });

  it('extracts per-field messages from ValidationProblemDetails', () => {
    const error = translate(
      response(400, {
        title: 'Validation failed',
        errors: {
          name: ['Company name must not be empty.'],
          websiteUrl: ['Website URL must be a valid, well-formed absolute URL.'],
        },
      }),
    );

    expect(error.fieldErrors.length).toBe(2);
    expect(messageForField(error, 'name')).toBe('Company name must not be empty.');
    expect(messageForField(error, 'websiteUrl')).toContain('well-formed');
  });

  it('lowercases the leading character so keys match form control names', () => {
    // The server may send PascalCase property names; the form controls are camelCase.
    const error = translate(response(400, { errors: { WebsiteUrl: ['bad url'] } }));

    expect(error.fieldErrors[0].field).toBe('websiteUrl');
  });

  it('falls back to the first field message when there is no detail', () => {
    const error = translate(response(400, { errors: { name: ['Name is required.'] } }));

    expect(error.message).toBe('Name is required.');
  });

  it('maps 401 to unauthorized', () => {
    expect(translate(response(401, {})).kind).toBe('unauthorized');
  });

  it('maps 404 to notFound', () => {
    expect(translate(response(404, {})).kind).toBe('notFound');
  });

  it('maps 409 to conflict', () => {
    expect(translate(response(409, { detail: 'Domain already registered.' })).kind).toBe('conflict');
  });

  it('maps 500 to unknown with a generic, non-leaking message', () => {
    const error = translate(response(500, {}));

    expect(error.kind).toBe('unknown');
    expect(error.message).toBe('Something went wrong. Please try again.');
  });

  it('never produces an empty message', () => {
    for (const status of [400, 401, 404, 409, 500, 503]) {
      expect(translate(response(status, {})).message.length).toBeGreaterThan(0);
    }
  });
});
