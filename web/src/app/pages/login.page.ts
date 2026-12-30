import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { AuthService } from '../core/auth.service';

@Component({
  selector: 'mc-login',
  standalone: true,
  imports: [FormsModule],
  template: `
    <div class="wrap">
      <form class="card panel" (ngSubmit)="submit()" #form="ngForm" novalidate>
        <div class="brand">
          <span class="mark" aria-hidden="true">M</span>
          <div>
            <h1>MedCore HMS</h1>
            <p class="muted small">Hospital management for your whole team</p>
          </div>
        </div>

        @if (error()) {
          <div class="banner error" role="alert">{{ error() }}</div>
        }

        <div>
          <label for="email">Work email</label>
          <input id="email" name="email" type="email" autocomplete="username" required
                 [(ngModel)]="email" [disabled]="busy()" />
        </div>

        <div>
          <label for="password">Password</label>
          <input id="password" name="password" type="password" autocomplete="current-password" required
                 [(ngModel)]="password" [disabled]="busy()" />
        </div>

        <button class="primary" type="submit" [disabled]="busy() || !form.valid">
          {{ busy() ? 'Signing in...' : 'Sign in' }}
        </button>

        <p class="small muted">Accounts are issued by your hospital administrator.</p>

        <div class="demo small">
          <strong>Demo build.</strong> Sign in as
          <code>admin&#64;sunrise.medcore.local</code> (hospital admin) or
          <code>doctor1.sunrise&#64;medcore.local</code> (doctor).
          Password for every seeded account: <code>MedCore&#64;2026</code>.
        </div>
      </form>
    </div>
  `,
  styles: [
    `
      .wrap { min-height: 100vh; display: grid; place-items: center; padding: 1.5rem; }
      .panel { width: min(400px, 100%); padding: 2rem; display: grid; gap: 1rem; }
      .brand { display: flex; align-items: center; gap: 0.75rem; margin-bottom: 0.25rem; }
      .brand div { display: grid; }
      .mark {
        width: 38px; height: 38px; border-radius: 10px; display: grid; place-items: center;
        background: var(--accent); color: #fff; font-weight: 700; font-size: 1.1rem;
      }
      button { width: 100%; padding: 0.65rem; }
      .demo {
        border-top: 1px solid var(--line); padding-top: 0.75rem; line-height: 1.5;
        color: var(--muted);
      }
      .demo code { font-size: 0.78rem; }
    `
  ]
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  email = '';
  password = '';
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);

  async submit(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);

    try {
      await this.auth.login(this.email.trim(), this.password);
      await this.router.navigate(['/dashboard']);
    } catch (error) {
      const response = error as HttpErrorResponse;
      this.error.set(
        response?.error?.error?.message ??
          (response?.status === 0 ? 'Cannot reach the server. Check your connection.' : 'Sign-in failed.')
      );
    } finally {
      this.busy.set(false);
    }
  }
}
