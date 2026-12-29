import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import { Patient } from '../core/models';

@Component({
  selector: 'mc-patients',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    <section class="card panel">
      <div class="spread">
        <div class="row">
          <input class="search" type="search" placeholder="Search by name, MRN or phone"
                 [ngModel]="search()" (ngModelChange)="onSearch($event)" aria-label="Search patients" />
        </div>
        @if (auth.can('patients:write')) {
          <button class="primary" type="button" (click)="toggleForm()">
            {{ showForm() ? 'Close' : 'Register patient' }}
          </button>
        }
      </div>

      @if (showForm()) {
        <form class="form" (ngSubmit)="register()" #form="ngForm" novalidate>
          <div class="fields">
            <div><label for="firstName">First name</label><input id="firstName" name="firstName" required [(ngModel)]="draft.firstName" /></div>
            <div><label for="lastName">Last name</label><input id="lastName" name="lastName" required [(ngModel)]="draft.lastName" /></div>
            <div><label for="dob">Date of birth</label><input id="dob" name="dob" type="date" required [(ngModel)]="draft.dateOfBirth" /></div>
            <div>
              <label for="gender">Gender</label>
              <select id="gender" name="gender" [(ngModel)]="draft.gender">
                <option value="Male">Male</option><option value="Female">Female</option><option value="Other">Other</option>
              </select>
            </div>
            <div><label for="phone">Phone</label><input id="phone" name="phone" [(ngModel)]="draft.phone" /></div>
            <div><label for="email">Email</label><input id="email" name="email" type="email" [(ngModel)]="draft.email" /></div>
          </div>
          @if (formError()) { <div class="banner error" role="alert">{{ formError() }}</div> }
          <div class="row">
            <button class="primary" type="submit" [disabled]="saving() || !form.valid">{{ saving() ? 'Saving...' : 'Register' }}</button>
            <span class="small muted">A medical record number is assigned automatically.</span>
          </div>
        </form>
      }

      @if (loading()) {
        <div class="stack">@for (i of [1,2,3,4,5]; track i) { <div class="skeleton"></div> }</div>
      } @else if (error()) {
        <div class="banner error" role="alert">{{ error() }}</div>
      } @else if (patients().length === 0) {
        <div class="empty">
          <strong>No patients match</strong>
          <p class="small muted">Try a different name, MRN or phone number.</p>
        </div>
      } @else {
        <table>
          <thead>
            <tr><th>Patient</th><th>MRN</th><th>Age</th><th>Contact</th><th>Portal</th><th></th></tr>
          </thead>
          <tbody>
            @for (patient of patients(); track patient.id) {
              <tr>
                <td><a [routerLink]="['/patients', patient.id]">{{ patient.fullName }}</a></td>
                <td class="small muted">{{ patient.mrn }}</td>
                <td>{{ patient.age }} · {{ patient.gender }}</td>
                <td class="small">{{ patient.phone ?? '—' }}</td>
                <td><span class="pill" [class.ok]="patient.hasPortalAccount">{{ patient.hasPortalAccount ? 'Active' : 'Not set up' }}</span></td>
                <td class="right"><a [routerLink]="['/patients', patient.id]" class="small">Open</a></td>
              </tr>
            }
          </tbody>
        </table>

        <div class="spread small muted">
          <span>{{ total() }} patients</span>
          <div class="row">
            <button type="button" [disabled]="page() === 1" (click)="go(page() - 1)">Previous</button>
            <span>Page {{ page() }} of {{ totalPages() }}</span>
            <button type="button" [disabled]="page() >= totalPages()" (click)="go(page() + 1)">Next</button>
          </div>
        </div>
      }
    </section>
  `,
  styles: [
    `
      .panel { padding: 1.1rem 1.25rem; display: grid; gap: 1rem; }
      .search { width: min(360px, 100%); }
      .form { display: grid; gap: 0.9rem; border-top: 1px solid var(--ink-100); padding-top: 1rem; }
      .fields { display: grid; gap: 0.9rem; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); }
      .empty { display: grid; gap: 0.35rem; padding: 2rem 0; text-align: center; }
      .right { text-align: right; }
    `
  ]
})
export class PatientsPage {
  private readonly api = inject(ApiService);
  readonly auth = inject(AuthService);

  readonly patients = signal<Patient[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  readonly formError = signal<string | null>(null);
  readonly showForm = signal(false);
  readonly page = signal(1);
  readonly total = signal(0);
  readonly totalPages = signal(1);
  readonly search = signal('');

  draft = { firstName: '', lastName: '', dateOfBirth: '', gender: 'Female', phone: '', email: '' };

  private searchTimer?: ReturnType<typeof setTimeout>;

  constructor() {
    void this.load();
  }

  onSearch(value: string): void {
    this.search.set(value);
    clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => {
      this.page.set(1);
      void this.load();
    }, 250);
  }

  go(page: number): void {
    this.page.set(page);
    void this.load();
  }

  toggleForm(): void {
    this.showForm.set(!this.showForm());
    this.formError.set(null);
  }

  async register(): Promise<void> {
    if (this.saving()) return;
    this.saving.set(true);
    this.formError.set(null);

    try {
      const hospitalId = this.auth.profile()?.hospitalId;
      await this.api.post<Patient>(`/api/hospitals/${hospitalId}/patients`, {
        ...this.draft,
        dateOfBirth: this.draft.dateOfBirth
      });
      this.draft = { firstName: '', lastName: '', dateOfBirth: '', gender: 'Female', phone: '', email: '' };
      this.showForm.set(false);
      await this.load();
    } catch (error) {
      this.formError.set(readError(error));
    } finally {
      this.saving.set(false);
    }
  }

  private async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      const hospitalId = this.auth.profile()?.hospitalId;
      const result = await this.api.getPage<Patient[]>(`/api/hospitals/${hospitalId}/patients`, {
        search: this.search(),
        page: this.page(),
        pageSize: 20
      });
      this.patients.set(result.items);
      this.total.set(result.meta.total);
      this.totalPages.set(Math.max(1, result.meta.totalPages));
    } catch {
      this.error.set('Could not load patients.');
    } finally {
      this.loading.set(false);
    }
  }
}

export function readError(error: unknown): string {
  const anyError = error as { error?: { error?: { message?: string } } };
  return anyError?.error?.error?.message ?? 'Something went wrong. Try again.';
}
