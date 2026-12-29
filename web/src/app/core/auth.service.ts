import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthResult, Envelope, Profile } from './models';

const TOKEN_KEY = 'medcore.access-token';
const PROFILE_KEY = 'medcore.profile';

/**
 * Holds the session. The access token lives in sessionStorage so a reload keeps
 * the user signed in; the refresh token stays in the httpOnly cookie and never
 * touches JavaScript.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  readonly profile = signal<Profile | null>(readProfile());
  readonly isSignedIn = computed(() => this.profile() !== null);
  readonly role = computed(() => this.profile()?.role ?? null);

  token(): string | null {
    return sessionStorage.getItem(TOKEN_KEY);
  }

  can(permission: string): boolean {
    return this.profile()?.permissions.includes(permission) ?? false;
  }

  async login(email: string, password: string): Promise<void> {
    const result = await firstValueFrom(
      this.http.post<Envelope<AuthResult>>('/api/auth/login', { email, password })
    );
    this.store(result.data);
  }

  async refresh(): Promise<boolean> {
    try {
      const result = await firstValueFrom(
        this.http.post<Envelope<AuthResult>>('/api/auth/refresh', {}, { withCredentials: true })
      );
      this.store(result.data);
      return true;
    } catch {
      this.clear();
      return false;
    }
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post('/api/auth/logout', {}, { withCredentials: true }));
    } catch {
      // A failed logout still clears the local session.
    }
    this.clear();
    await this.router.navigate(['/login']);
  }

  clear(): void {
    sessionStorage.removeItem(TOKEN_KEY);
    sessionStorage.removeItem(PROFILE_KEY);
    this.profile.set(null);
  }

  private store(result: AuthResult): void {
    sessionStorage.setItem(TOKEN_KEY, result.accessToken);
    sessionStorage.setItem(PROFILE_KEY, JSON.stringify(result.user));
    this.profile.set(result.user);
  }
}

function readProfile(): Profile | null {
  const raw = sessionStorage.getItem(PROFILE_KEY);
  if (!raw) return null;
  try {
    return JSON.parse(raw) as Profile;
  } catch {
    return null;
  }
}
