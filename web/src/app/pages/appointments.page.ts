import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import { Appointment, AppointmentStatus, Doctor, Patient, Slot } from '../core/models';
import { readError } from './patients.page';

@Component({
  selector: 'mc-appointments',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    <section class="card panel">
      <div class="spread">
        <div class="row wrap">
          <div>
            <label for="date">Date</label>
            <input id="date" type="date" [ngModel]="date()" (ngModelChange)="onDate($event)" />
          </div>
          <div>
            <label for="status">Status</label>
            <select id="status" [ngModel]="status()" (ngModelChange)="onStatus($event)">
              <option value="">All</option>
              @for (option of statuses; track option) { <option [value]="option">{{ option }}</option> }
            </select>
          </div>
        </div>
        @if (auth.can('appointments:write')) {
          <button class="primary" type="button" (click)="toggleBook()">{{ booking() ? 'Close' : 'Book appointment' }}</button>
        }
      </div>

      @if (booking()) {
        <form class="form" (ngSubmit)="book()" #form="ngForm" novalidate>
          <div class="fields">
            <div>
              <label for="patient">Patient</label>
              <select id="patient" name="patient" required [ngModel]="draft.patientId" (ngModelChange)="draft.patientId = $event">
                <option value="" disabled>Select a patient</option>
                @for (patient of patients(); track patient.id) {
                  <option [value]="patient.id">{{ patient.fullName }} · {{ patient.mrn }}</option>
                }
              </select>
            </div>
            <div>
              <label for="doctor">Doctor</label>
              <select id="doctor" name="doctor" required [ngModel]="draft.doctorId" (ngModelChange)="onDoctor($event)">
                <option value="" disabled>Select a doctor</option>
                @for (doctor of doctors(); track doctor.id) {
                  <option [value]="doctor.id">{{ doctor.fullName }} · {{ doctor.specialisation }}</option>
                }
              </select>
            </div>
            <div>
              <label for="slot">Slot</label>
              <select id="slot" name="slot" required [ngModel]="draft.start" [disabled]="slots().length === 0">
                <option value="" disabled>{{ slots().length ? 'Select a slot' : 'Pick a doctor first' }}</option>
                @for (slot of availableSlots(); track slot.start) {
                  <option [value]="slot.start">{{ clock(slot.start) }}</option>
                }
              </select>
            </div>
            <div>
              <label for="type">Type</label>
              <select id="type" name="type" [(ngModel)]="draft.type">
                <option value="Opd">OPD</option><option value="FollowUp">Follow-up</option><option value="Emergency">Emergency</option>
              </select>
            </div>
          </div>
          <div>
            <label for="reason">Reason (optional)</label>
            <input id="reason" name="reason" [(ngModel)]="draft.reason" />
          </div>
          @if (bookError()) { <div class="banner error" role="alert">{{ bookError() }}</div> }
          <button class="primary" type="submit" [disabled]="saving() || !form.valid">{{ saving() ? 'Booking...' : 'Book' }}</button>
        </form>
      }

      @if (loading()) {
        <div class="stack">@for (i of [1,2,3,4]; track i) { <div class="skeleton"></div> }</div>
      } @else if (error()) {
        <div class="banner error" role="alert">{{ error() }}</div>
      } @else if (appointments().length === 0) {
        <div class="empty"><strong>Nothing scheduled</strong><p class="small muted">No appointments for this day and filter.</p></div>
      } @else {
        <table>
          <thead><tr><th>Time</th><th>Patient</th><th>Doctor</th><th>Type</th><th>Status</th><th></th></tr></thead>
          <tbody>
            @for (appointment of appointments(); track appointment.id) {
              <tr>
                <td>{{ clock(appointment.start) }}</td>
                <td>{{ appointment.patientName }} <span class="small muted">{{ appointment.patientMrn }}</span></td>
                <td>{{ appointment.doctorName }}</td>
                <td class="small">{{ appointment.type }}</td>
                <td><span class="pill" [class.ok]="appointment.status === 'Completed'" [class.warn]="appointment.status === 'InProgress'" [class.bad]="appointment.status === 'Cancelled'">{{ appointment.status }}</span></td>
                <td class="actions">
                  @if (appointment.status === 'Pending') {
                    <button type="button" class="ghost small" (click)="changeStatus(appointment, 'Confirmed')">Confirm</button>
                  }
                  @if (appointment.status === 'Confirmed') {
                    <button type="button" class="ghost small" (click)="changeStatus(appointment, 'InProgress')">Start</button>
                  }
                  @if (appointment.status === 'InProgress') {
                    <button type="button" class="ghost small" (click)="changeStatus(appointment, 'Completed')">Complete</button>
                  }
                  @if (appointment.status === 'InProgress' || appointment.status === 'Confirmed') {
                    <a [routerLink]="['/appointments', appointment.id, 'encounter']" class="small">Encounter</a>
                  }
                  @if (appointment.status !== 'Completed' && appointment.status !== 'Cancelled') {
                    <button type="button" class="ghost small" (click)="changeStatus(appointment, 'Cancelled')">Cancel</button>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
      }
    </section>
  `,
  styles: [
    `
      .panel { padding: 1.1rem 1.25rem; display: grid; gap: 1rem; }
      .form { display: grid; gap: 0.9rem; border-top: 1px solid var(--ink-100); padding-top: 1rem; }
      .fields { display: grid; gap: 0.9rem; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); }
      .empty { padding: 2rem 0; text-align: center; display: grid; gap: 0.35rem; }
      .actions { display: flex; gap: 0.5rem; justify-content: flex-end; flex-wrap: wrap; }
      .wrap { flex-wrap: wrap; }
      input[type='date'] { width: 170px; }
      select { width: auto; min-width: 150px; }
    `
  ]
})
export class AppointmentsPage {
  private readonly api = inject(ApiService);
  readonly auth = inject(AuthService);

  readonly statuses: AppointmentStatus[] = ['Pending', 'Confirmed', 'InProgress', 'Completed', 'Cancelled', 'NoShow'];
  readonly appointments = signal<Appointment[]>([]);
  readonly doctors = signal<Doctor[]>([]);
  readonly patients = signal<Patient[]>([]);
  readonly slots = signal<Slot[]>([]);
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly bookError = signal<string | null>(null);
  readonly booking = signal(false);
  readonly date = signal(new Date().toISOString().slice(0, 10));
  readonly status = signal<string>('');

  readonly availableSlots = computed(() => this.slots().filter((slot) => slot.available));

  draft = { patientId: '', doctorId: '', start: '', type: 'Opd', reason: '' };

  constructor() {
    void this.bootstrap();
  }

  onDate(value: string): void {
    this.date.set(value);
    void this.load();
  }

  onStatus(value: string): void {
    this.status.set(value);
    void this.load();
  }

  async onDoctor(doctorId: string): Promise<void> {
    this.draft.doctorId = doctorId;
    this.draft.start = '';
    this.slots.set([]);
    if (!doctorId) return;
    try {
      this.slots.set(await this.api.get<Slot[]>(`/api/doctors/${doctorId}/slots`, { date: this.date() }));
    } catch {
      this.bookError.set('Could not load the doctor’s slots for that day.');
    }
  }

  toggleBook(): void {
    this.booking.set(!this.booking());
    this.bookError.set(null);
  }

  clock(value: string): string {
    return new Date(value).toLocaleTimeString('en-IN', { hour: '2-digit', minute: '2-digit' });
  }

  async book(): Promise<void> {
    if (this.saving()) return;
    this.saving.set(true);
    this.bookError.set(null);

    try {
      await this.api.post<Appointment>('/api/appointments', {
        patientId: this.draft.patientId,
        doctorId: this.draft.doctorId,
        start: this.draft.start,
        type: this.draft.type,
        reason: this.draft.reason || null
      });
      this.draft = { patientId: '', doctorId: '', start: '', type: 'Opd', reason: '' };
      this.slots.set([]);
      this.booking.set(false);
      await this.load();
    } catch (error) {
      this.bookError.set(readError(error));
    } finally {
      this.saving.set(false);
    }
  }

  async changeStatus(appointment: Appointment, status: AppointmentStatus): Promise<void> {
    try {
      await this.api.patch<Appointment>(`/api/appointments/${appointment.id}/status`, {
        status,
        reason: status === 'Cancelled' ? 'Cancelled from the schedule' : null
      });
      await this.load();
    } catch (error) {
      this.error.set(readError(error));
    }
  }

  private async bootstrap(): Promise<void> {
    const hospitalId = this.auth.profile()?.hospitalId;
    try {
      const [doctors, patients] = await Promise.all([
        this.api.getPage<Doctor[]>(`/api/hospitals/${hospitalId}/doctors`, { pageSize: 50 }),
        this.api.getPage<Patient[]>(`/api/hospitals/${hospitalId}/patients`, { pageSize: 50 })
      ]);
      this.doctors.set(doctors.items);
      this.patients.set(patients.items);
    } catch {
      this.error.set('Could not load the booking options.');
    }
    await this.load();
  }

  private async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      const from = new Date(`${this.date()}T00:00:00Z`);
      const to = new Date(from.getTime() + 24 * 60 * 60 * 1000);
      this.appointments.set(
        await this.api.get<Appointment[]>('/api/appointments', {
          from: from.toISOString(),
          to: to.toISOString(),
          status: this.status() || undefined,
          pageSize: 50
        })
      );
    } catch {
      this.error.set('Could not load appointments.');
    } finally {
      this.loading.set(false);
    }
  }
}
