export interface Credentials {
  readonly username: string;
  readonly password: string;
}

export interface UserProfile {
  readonly username: string;
  readonly displayName: string;
  readonly roles: readonly string[];
}

/**
 * An issued access token. `expiresAtUtc` is kept alongside the token so the
 * client can decide a session is stale without decoding the JWT — the token's
 * contents are the server's business, not the UI's.
 */
export interface AuthSession {
  readonly accessToken: string;
  readonly tokenType: string;
  readonly expiresAtUtc: string;
  readonly user: UserProfile;
}
