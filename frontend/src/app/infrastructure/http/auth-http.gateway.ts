import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map } from 'rxjs';
import { AuthSession, Credentials, UserProfile } from '@domain/models/auth.model';
import { AuthGatewayPort } from '@domain/ports/auth.port';
import { environment } from '@env/environment';
import { toAppError } from './problem-details';

/** Wire shape of POST /api/auth/login. */
interface AuthenticationResponse {
  readonly accessToken: string;
  readonly tokenType: string;
  readonly expiresIn: number;
  readonly expiresAtUtc: string;
  readonly user: UserProfile;
}

/** Driven adapter: implements the auth port over the REST API. */
@Injectable()
export class AuthHttpGateway implements AuthGatewayPort {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/api/auth`;

  login(credentials: Credentials): Observable<AuthSession> {
    return this.http
      .post<AuthenticationResponse>(`${this.baseUrl}/login`, credentials)
      .pipe(
        map((response) => ({
          accessToken: response.accessToken,
          tokenType: response.tokenType,
          expiresAtUtc: response.expiresAtUtc,
          user: response.user,
        })),
        catchError((error: HttpErrorResponse) => toAppError(error)),
      );
  }

  me(): Observable<UserProfile> {
    return this.http
      .get<UserProfile>(`${this.baseUrl}/me`)
      .pipe(catchError((error: HttpErrorResponse) => toAppError(error)));
  }
}
