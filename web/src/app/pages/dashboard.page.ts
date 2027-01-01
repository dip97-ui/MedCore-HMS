import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import { AnalyticsOverview, Appointment } from '../core/models';

@Component({
  selector: 'mc-dashboard',
  standalone: true,
  imports: [RouterLink],
  template: `
    @if (loading()) {
      <div class="grid">
        @for (i of [1, 2, 3, 4]; track i) {
          <div class="card tile"><div class="skeleton" style="width: 40%"></div><div class="skeleton" style="width: 65%; height: 1.6rem"></div></div>
        }
      </div>
    } @else if (error()) {
      <div class="banner error" role="alert">{{ error() }}</div>
    } @else {
      @if (scopeNote(); as note) {
        <div class="banner info" role="status">{{ note }}</div>
      }

      <section class="grid" aria-label="Today at a glance">
        @for (tile of tiles(); track tile.label) {
          <div class="card tile">
            <span class="small muted">{{ tile.label }}</span>
            <strong class="value">{{ tile.value }}</strong>
            @if (tile.hint) { <span class="small muted">{{ tile.hint }}</span> }
          </div>
        }
      </section>

      @if (overview(); as data) {
        <section class="card panel">
          <div class="spread">
            <h2>Revenue, last 7 days</h2>
            <span class="small muted">Collected against issued invoices</span>
          </div>
          <div class="chart" role="img" [attr.aria-label]="'Revenue for the last seven days: ' + chartLabel(data)">
            @for (point of data.revenueLast7Days; track point.label) {
              <div class="bar-wrap">
                <div class="bar" [style.height.%]="barHeight(point.value)" [attr.title]="point.label + ': ' + money(point.value)"></div>
                <span class="small muted">{{ point.label }}</span>
              </div>
            }
          </div>
        </section>

        <section class="card panel">
          <h2>Appointment volume</h2>
          <table>
            <thead><tr><th>Day</th><th>Appointments</th></tr></thead>
            <tbody>
              @for (point of data.appointmentVolumeLast7Days; track point.label) {
                <tr><td>{{ point.label }}</td><td>{{ point.value }}</td></tr>
              }
            </tbody>
          </table>
        </section>

        @if (data.hospitals.length > 1) {
          <section class="card panel">
            <div class="spread">
              <h2>Hospitals</h2>
              <span class="small muted">The tiles above are the total across these</span>
            </div>
            <table>
              <thead>
                <tr><th>Hospital</th><th>Revenue today</th><th>Appointments</th><th>Beds</th><th>Status</th></tr>
              </thead>
              <tbody>
                @for (row of data.hospitals; track row.hospitalId) {
                  <tr>
                    <td>{{ row.hospitalName }}</td>
                    <td>{{ money(row.summary.revenueToday) }}</td>
                    <td>{{ row.summary.appointmentsToday }}</td>
                    <td>{{ row.summary.occupiedBeds }}/{{ row.summary.totalBeds }}</td>
                    <td><span class="pill" [class.ok]="row.status === 'Verified'">{{ row.status }}</span></td>
                  </tr>
                }
              </tbody>
            </table>
          </section>
        }
      }

      @if (todayAppointments().length > 0) {
        <section class="card panel">
          <div class="spread">
            <h2>Your appointments today</h2>
            <a routerLink="/appointments" class="small">See all</a>
          </div>
          <table>
            <thead><tr><th>Time</th><th>Patient</th><th>Status</th><th></th></tr></thead>
            <tbody>
              @for (appointment of todayAppointments(); track appointment.id) {
                <tr>
                  <td>{{ time(appointment.start) }}</td>
                  <td>{{ appointment.patientName }} <span class="small muted">{{ appointment.patientMrn }}</span></td>
                  <td><span class="pill" [class.ok]="appointment.status === 'Completed'" [class.warn]="appointment.status === 'InProgress'">{{ appointment.status }}</span></td>
                  <td class="right">
                    <a [routerLink]="['/appointments', appointment.id, 'encounter']" class="small">Open encounter</a>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </section>
      }
    }
  `,
  styles: [
    `
      .grid { display: grid; gap: 1rem; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); }
      .tile { padding: 1rem 1.1rem; display: grid; gap: 0.35rem; }
      .value { font-size: 1.6rem; font-weight: 600; letter-spacing: -0.02em; }
      .panel { padding: 1.1rem 1.25rem; display: grid; gap: 1rem; }
      .chart { display: grid; grid-auto-flow: column; gap: 0.75rem; align-items: end; height: 160px; }
      .bar-wrap { display: grid; gap: 0.4rem; justify-items: center; align-content: end; height: 100%; }
      .bar { width: 100%; min-width: 28px; background: var(--accent); border-radius: 6px 6px 0 0; min-height: 2px; }
      .right { text-align: right; }
    `
  ]
})
export class DashboardPage {
  private readonly api = inject(ApiService);
  readonly auth = inject(AuthService);

  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly overview = signal<AnalyticsOverview | null>(null);
  readonly todayAppointments = signal<Appointment[]>([]);

  /** Says out loud what the figures cover, so a platform total is never mistaken for one hospital. */
  readonly scopeNote = computed(() => {
    const data = this.overview();
    if (!data) return null;
    if (data.scope.kind === 'platform') {
      const hospitals = data.hospitals.length;
      return `Platform view: every hospital on the platform, ${hospitals} in total. Sign in as a hospital user to see one hospital on its own.`;
    }
    return data.scope.hospitalName ? `${data.scope.hospitalName} only` : null;
  });

  readonly tiles = computed(() => {
    const data = this.overview();
    if (!data) {
      return [
        { label: 'Appointments today', value: String(this.todayAppointments().length), hint: 'On your schedule' },
        { label: 'Patients', value: '—', hint: 'Open the patient list' }
      ];
    }

    const summary = data.summary;
    return [
      { label: 'Revenue today', value: this.money(summary.revenueToday), hint: 'Collected' },
      { label: 'Appointments today', value: String(summary.appointmentsToday), hint: `${summary.patientsToday} new patients` },
      { label: 'Beds occupied', value: `${summary.occupiedBeds}/${summary.totalBeds}`, hint: 'Across all rooms' },
      { label: 'Low stock items', value: String(summary.lowStockMedicines), hint: `${summary.pendingLabApprovals} lab reports to approve` }
    ];
  });

  constructor() {
    void this.load();
  }

  private async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      if (this.auth.can('analytics:read')) {
        this.overview.set(await this.api.get<AnalyticsOverview>('/api/analytics/overview'));
      } else if (this.auth.role() === 'Doctor') {
        const profile = this.auth.profile();
        const doctors = await this.api.get<{ id: string; userId: string }[]>(
          `/api/hospitals/${profile?.hospitalId}/doctors?pageSize=50`
        );
        const mine = doctors.find((doctor) => doctor.userId === profile?.id);
        if (mine) {
          this.todayAppointments.set(await this.api.get<Appointment[]>(`/api/doctors/${mine.id}/appointments/today`));
        }
      }
    } catch {
      this.error.set('Could not load the dashboard. Pull to refresh or sign in again.');
    } finally {
      this.loading.set(false);
    }
  }

  money(value: number): string {
    return new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 0 }).format(value);
  }

  time(value: string): string {
    return new Date(value).toLocaleTimeString('en-IN', { hour: '2-digit', minute: '2-digit' });
  }

  barHeight(value: number): number {
    const series = this.overview()?.revenueLast7Days ?? [];
    const max = Math.max(...series.map((point) => point.value), 1);
    return Math.max(4, Math.round((value / max) * 100));
  }

  chartLabel(data: AnalyticsOverview): string {
    return data.revenueLast7Days.map((point) => `${point.label} ${this.money(point.value)}`).join(', ');
  }
}
