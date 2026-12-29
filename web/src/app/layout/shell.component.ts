import { Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { ApiService } from '../core/api.service';

interface NavItem {
  label: string;
  path: string;
  permission: string;
}

@Component({
  selector: 'mc-shell',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <div class="shell">
      <aside class="sidebar">
        <div class="brand">
          <span class="mark" aria-hidden="true">M</span>
          <div>
            <strong>MedCore</strong>
            <span class="small muted">{{ auth.profile()?.hospitalName ?? 'Platform' }}</span>
          </div>
        </div>

        <nav aria-label="Main">
          @for (item of visibleNav(); track item.path) {
            <a [routerLink]="item.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: false }">
              {{ item.label }}
            </a>
          }
        </nav>

        <div class="who">
          <div>
            <strong class="small">{{ auth.profile()?.fullName }}</strong>
            <span class="small muted">{{ roleLabel() }}</span>
          </div>
          <button class="ghost small" type="button" (click)="signOut()">Sign out</button>
        </div>
      </aside>

      <div class="main">
        <header class="topbar">
          <div class="row">
            <h1>{{ heading() }}</h1>
          </div>
          <div class="row">
            <span class="pill" [class.warn]="unread() > 0" [attr.aria-label]="unread() + ' unread notifications'">
              {{ unread() }} unread
            </span>
          </div>
        </header>

        <main class="content">
          <router-outlet />
        </main>
      </div>
    </div>
  `,
  styles: [
    `
      .shell { display: grid; grid-template-columns: 240px 1fr; min-height: 100vh; }
      .sidebar {
        display: flex; flex-direction: column; gap: 1.25rem;
        padding: 1.25rem 1rem; background: #fff; border-right: 1px solid var(--ink-300);
      }
      .brand { display: flex; align-items: center; gap: 0.65rem; }
      .brand div { display: grid; }
      .mark {
        width: 32px; height: 32px; border-radius: 9px; display: grid; place-items: center;
        background: var(--accent); color: #fff; font-weight: 700;
      }
      nav { display: grid; gap: 0.15rem; }
      nav a {
        padding: 0.5rem 0.65rem; border-radius: 8px; color: var(--ink-700);
        text-decoration: none; font-size: 0.9375rem;
      }
      nav a:hover { background: var(--ink-100); text-decoration: none; }
      nav a.active { background: var(--accent-soft); color: var(--accent); font-weight: 600; }
      .who { margin-top: auto; display: grid; gap: 0.4rem; padding-top: 1rem; border-top: 1px solid var(--ink-100); }
      .main { display: flex; flex-direction: column; min-width: 0; }
      .topbar {
        display: flex; align-items: center; justify-content: space-between;
        padding: 1rem 1.75rem; background: #fff; border-bottom: 1px solid var(--ink-300);
      }
      .content { padding: 1.5rem 1.75rem 3rem; display: grid; gap: 1.25rem; align-content: start; }
      @media (max-width: 860px) {
        .shell { grid-template-columns: 1fr; }
        .sidebar { flex-direction: row; flex-wrap: wrap; align-items: center; border-right: none; border-bottom: 1px solid var(--ink-300); }
        nav { grid-auto-flow: column; overflow-x: auto; }
        .who { margin: 0; border: none; padding: 0; }
      }
    `
  ]
})
export class ShellComponent {
  readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  readonly unread = signal(0);

  private readonly nav: NavItem[] = [
    { label: 'Dashboard', path: '/dashboard', permission: '' },
    { label: 'Patients', path: '/patients', permission: 'patients:read' },
    { label: 'Appointments', path: '/appointments', permission: 'appointments:read' },
    { label: 'Invoices', path: '/invoices', permission: 'billing:read' },
    { label: 'Pharmacy', path: '/pharmacy', permission: 'pharmacy:read' },
    { label: 'Laboratory', path: '/lab', permission: 'lab:read' }
  ];

  readonly visibleNav = computed(() =>
    this.nav.filter((item) => !item.permission || this.auth.can(item.permission))
  );

  readonly roleLabel = computed(() => {
    const role = this.auth.role() ?? '';
    return role.replace(/([a-z])([A-Z])/g, '$1 $2');
  });

  readonly heading = computed(() => {
    const path = this.router.url.split('?')[0];
    const match = this.nav.find((item) => path.startsWith(item.path));
    return match?.label ?? 'MedCore';
  });

  constructor() {
    this.loadUnread();
  }

  private async loadUnread(): Promise<void> {
    try {
      this.unread.set(await this.api.get<number>('/api/notifications/unread-count'));
    } catch {
      this.unread.set(0);
    }
  }

  async signOut(): Promise<void> {
    await this.auth.logout();
  }
}
