import { Component, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService } from '../core/api.service';
import { MedicalRecord, PatientDetail } from '../core/models';

@Component({
  selector: 'mc-patient-detail',
  standalone: true,
  imports: [RouterLink],
  template: `
    @if (loading()) {
      <div class="card panel"><div class="skeleton" style="width: 40%"></div><div class="skeleton"></div></div>
    } @else if (error()) {
      <div class="banner error" role="alert">{{ error() }}</div>
    } @else if (detail(); as data) {
      <section class="card panel">
        <div class="spread">
          <div>
            <h2>{{ data.patient.fullName }}</h2>
            <p class="small muted">{{ data.patient.mrn }} · {{ data.patient.age }} years · {{ data.patient.gender }}</p>
          </div>
          <a routerLink="/patients" class="small">Back to patients</a>
        </div>

        <dl class="facts">
          <div><dt>Phone</dt><dd>{{ data.patient.phone ?? '—' }}</dd></div>
          <div><dt>Email</dt><dd>{{ data.patient.email ?? '—' }}</dd></div>
          <div><dt>Blood group</dt><dd>{{ data.patient.bloodGroup ?? '—' }}</dd></div>
          <div><dt>Emergency contact</dt><dd>{{ data.emergencyName ?? '—' }} {{ data.emergencyPhone ?? '' }}</dd></div>
          <div><dt>Visits</dt><dd>{{ data.visitCount }}</dd></div>
          <div><dt>Last visit</dt><dd>{{ data.lastVisit ? date(data.lastVisit) : '—' }}</dd></div>
        </dl>

        <div>
          <h3>Allergies</h3>
          @if (data.allergies.length === 0) {
            <p class="small muted">None recorded.</p>
          } @else {
            <div class="row wrap">
              @for (allergy of data.allergies; track allergy.id) {
                <span class="pill bad">{{ allergy.allergen }}{{ allergy.severity ? ' · ' + allergy.severity : '' }}</span>
              }
            </div>
          }
        </div>
      </section>

      <section class="card panel">
        <h2>Medical records</h2>
        @if (records().length === 0) {
          <p class="small muted">No encounters recorded yet.</p>
        } @else {
          <table>
            <thead><tr><th>Date</th><th>Doctor</th><th>Complaint</th><th>Diagnosis</th><th>Prescriptions</th><th>Lab orders</th></tr></thead>
            <tbody>
              @for (record of records(); track record.id) {
                <tr>
                  <td>{{ date(record.createdAt) }}</td>
                  <td>{{ record.doctorName }}</td>
                  <td>{{ record.chiefComplaint }}</td>
                  <td>{{ record.diagnosis ?? '—' }}</td>
                  <td>{{ record.prescriptionCount }}</td>
                  <td>{{ record.labOrderCount }}</td>
                </tr>
              }
            </tbody>
          </table>
        }
      </section>
    }
  `,
  styles: [
    `
      .panel { padding: 1.1rem 1.25rem; display: grid; gap: 1.25rem; }
      .facts { display: grid; gap: 0.9rem; grid-template-columns: repeat(auto-fit, minmax(160px, 1fr)); margin: 0; }
      dt { font-size: 0.75rem; text-transform: uppercase; letter-spacing: 0.04em; color: var(--ink-500); }
      dd { margin: 0.2rem 0 0; }
      .wrap { flex-wrap: wrap; }
    `
  ]
})
export class PatientDetailPage {
  private readonly api = inject(ApiService);

  readonly patientId = input.required<string>();
  readonly detail = signal<PatientDetail | null>(null);
  readonly records = signal<MedicalRecord[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  constructor() {
    queueMicrotask(() => void this.load());
  }

  date(value: string): string {
    return new Date(value).toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' });
  }

  private async load(): Promise<void> {
    this.loading.set(true);
    try {
      this.detail.set(await this.api.get<PatientDetail>(`/api/patients/${this.patientId()}`));
      this.records.set(await this.api.get<MedicalRecord[]>(`/api/patients/${this.patientId()}/medical-records`));
    } catch {
      this.error.set('Could not load this patient.');
    } finally {
      this.loading.set(false);
    }
  }
}
