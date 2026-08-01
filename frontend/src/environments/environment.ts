/**
 * Development configuration.
 *
 * The base URL is absolute rather than proxied so the CORS path the backend
 * actually configures is exercised during development, instead of being hidden
 * by a dev-server proxy and only failing once deployed.
 */
export const environment = {
  production: false,
  apiBaseUrl: 'http://localhost:5000',
};
