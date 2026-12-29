import { Component, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService } from '../core/api.service';
import { Appointment, LabOrder, MedicalRecord } from '../core/models';
import { readError } from './patients.page';

@Component({
  selector: 'mc-encounter',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    @if (loading()) {
      <div class="card panel"><div class="skeleton" style="width: 30%"></div><div class="skeleton"></div></div>
    } @else if (error()) {
      <div class="banner error" role="alert">{{ error() }}</div>
    } @else if (appointment(); as visit) {
      <section class="card panel">
        <div class="spread">
          <div>
            <h2>{{ visit.patientName }}</h2>
            <p class="small muted">
              {{ visit.patientMrn }} · {{ clock(visit.start) }} with {{ visit.doctorName }}
              <span class="pill" [class.warn]="visit.status === 'InProgress'">{{ visit.status }}</span>
            </p>
          </div>
          <a routerLink="/appointments" class="small">Back to schedule</a>
        </div>

        @if (!record()) {
          <form class="form" (ngSubmit)="createRecord()" #form="ngForm" novalidate>
            <h3>Open the encounter</h3>
            <div>
              <label for="complaint">Chief complaint</label>
              <input id="complaint" name="complaint" required [(ngModel)]="draft.chiefComplaint" placeholder="Chest tightness on exertion" />
            </div>
            <div class="fields">
              <div><label for="symptoms">Symptoms</label><input id="symptoms" name="symptoms" [(ngModel)]="draft.symptoms" /></div>
              <div><label for="diagnosis">Diagnosis</label><input id="diagnosis" name="diagnosis" [(ngModel)]="draft.diagnosis" /></div>
              <div><label for="icd">ICD-10 code</label><input id="icd" name="icd" [(ngModel)]="draft.icd10" placeholder="I20.9" /></div>
            </div>
            <div class="fields">
              <div><label for="systolic">BP systolic</label><input id="systolic" name="systolic" type="number" [(ngModel)]="draft.bpSystolic" /></div>
              <div><label for="diastolic">BP diastolic</label><input id="diastolic" name="diastolic" type="number" [(ngModel)]="draft.bpDiastolic" /></div>
              <div><label for="pulse">Pulse</label><input id="pulse" name="pulse" type="number" [(ngModel)]="draft.pulse" /></div>
              <div><label for="temp">Temperature (°C)</label><input id="temp" name="temp" type="number" step="0.1" [(ngModel)]="draft.temperatureC" /></div>
              <div><label for="spo2">SpO2 (%)</label><input id="spo2" name="spo2" type="number" [(ngModel)]="draft.spo2" /></div>
              <div><label for="height">Height (cm)</label><input id="height" name="height" type="number" step="0.1" [(ngModel)]="draft.heightCm" /></div>
              <div><label for="weight">Weight (kg)</label><input id="weight" name="weight" type="number" step="0.1" [(ngModel)]="draft.weightKg" /></div>
            </div>
            <div>
              <label for="plan">Treatment plan</label>
              <textarea id="plan" name="plan" rows="2" [(ngModel)]="draft.treatmentPlan"></textarea>
            </div>
            @if (formError()) { <div class="banner error" role="alert">{{ formError() }}</div> }
            <button class="primary" type="submit" [disabled]="saving() || !form.valid">{{ saving() ? 'Saving...' : 'Save record' }}</button>
          </form>
        } @else if (record(); as note) {
          <div class="note">
            <dl class="facts">
              <div><dt>Complaint</dt><dd>{{ note.chiefComplaint }}</dd></div>
              <div><dt>Diagnosis</dt><dd>{{ note.diagnosis ?? '—' }}</dd></div>
              <div><dt>ICD-10</dt><dd>{{ note.icd10Codes.length ? note.icd10Codes.join(', ') : '—' }}</dd></div>
              <div><dt>Plan</dt><dd>{{ note.treatmentPlan ?? '—' }}</dd></div>
              @if (note.vitals; as vitals) {
                <div><dt>BP</dt><dd>{{ vitals.bpSystolic ?? '—' }}/{{ vitals.bpDiastolic ?? '—' }} mmHg</dd></div>
                <div><dt>Pulse</dt><dd>{{ vitals.pulse ?? '—' }} bpm</dd></div>
                <div><dt>BMI</dt><dd>{{ vitals.bmi ?? '—' }}</dd></div>
              }
            </dl>
          </div>

          <div class="split">
            <form class="form" (ngSubmit)="addPrescription()" #rx="ngForm" novalidate>
              <h3>Prescribe</h3>
              <div class="fields">
                <div><label for="medicine">Medicine</label><input id="medicine" name="medicine" required [(ngModel)]="rxDraft.medicineName" /></div>
                <div><label for="dosage">Dosage</label><input id="dosage" name="dosage" required [(ngModel)]="rxDraft.dosage" placeholder="5 mg" /></div>
                <div>
                  <label for="frequency">Frequency</label>
                  <select id="frequency" name="frequency" [(ngModel)]="rxDraft.frequency">
                    <option value="OnceDaily">Once daily</option><option value="TwiceDaily">Twice daily</option>
                    <option value="ThriceDaily">Three times daily</option><option value="WhenRequired">When required</option>
                  </select>
                </div>
                <div><label for="days">Days</label><input id="days" name="days" type="number" min="1" [(ngModel)]="rxDraft.durationDays" /></div>
                <div><label for="qty">Quantity</label><input id="qty" name="qty" type="number" min="1" [(ngModel)]="rxDraft.quantity" /></div>
              </div>
              @if (rxMessage()) { <div class="banner info">{{ rxMessage() }}</div> }
              <button type="submit" [disabled]="saving() || !rx.valid">Issue prescription</button>
            </form>

            <form class="form" (ngSubmit)="orderLabs()" #labs="ngForm" novalidate>
              <h3>Order lab tests</h3>
              <div>
                <label for="tests">Test codes (comma separated)</label>
                <input id="tests" name="tests" required [(ngModel)]="labCodes" placeholder="HGB, FBS" />
                <p class="small muted">Catalogue: {{ catalogue().join(', ') || 'loading...' }}</p>
              </div>
              @if (labMessage()) { <div class="banner info">{{ labMessage() }}</div> }
              <button type="submit" [disabled]="saving() || !labs.valid">Send to laboratory</button>
            </form>
          </div>

          @if (labOrders().length > 0) {
            <div>
              <h3>Lab orders for this encounter</h3>
              <table>
                <thead><tr><th>Tests</th><th>Status</th><th>Ordered</th></tr></thead>
                <tbody>
                  @for (order of labOrders(); track order.id) {
                    <tr>
                      <td>{{ order.items.map(item => item.testName).join(', ') }}</td>
                      <td><span class="pill">{{ order.status }}</span></td>
                      <td class="small muted">{{ clock(order.orderedAt) }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        }
      </section>
    }
  `,
  styles: [
    `
      .panel { padding: 1.1rem 1.25rem; display: grid; gap: 1.25rem; }
      .form { display: grid; gap: 0.9rem; }
      .fields { display: grid; gap: 0.9rem; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); }
      .facts { display: grid; gap: 0.9rem; grid-template-columns: repeat(auto-fit, minmax(160px, 1fr)); margin: 0; }
      dt { font-size: 0.75rem; text-transform: uppercase; letter-spacing: 0.04em; color: var(--ink-500); }
      dd { margin: 0.2rem 0 0; }
      .split { display: grid; gap: 1.5rem; grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); }
      .note { border-top: 1px solid var(--ink-100); padding-top: 1rem; }
    `
  ]
})
export class EncounterPage {
  private readonly api = inject(ApiService);

  readonly appointmentId = input.required<string>();
  readonly appointment = signal<Appointment | null>(null);
  readonly record = signal<MedicalRecord | null>(null);
  readonly labOrders = signal<LabOrder[]>([]);
  readonly catalogue = signal<string[]>([]);
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly formError = signal<string | null>(null);
  readonly rxMessage = signal<string | null>(null);
  readonly labMessage = signal<string | null>(null);

  draft = {
    chiefComplaint: '', symptoms: '', diagnosis: '', icd10: '', treatmentPlan: '',
    bpSystolic: null as number | null, bpDiastolic: null as number | null, pulse: null as number | null,
    temperatureC: null as number | null, spo2: null as number | null,
    heightCm: null as number | null, weightKg: null as number | null
  };

  rxDraft = { medicineName: '', dosage: '', frequency: 'OnceDaily', durationDays: 5, quantity: 10 };
  labCodes = '';

  constructor() {
    queueMicrotask(() => void this.load());
  }

  clock(value: string): string {
    return new Date(value).toLocaleString('en-IN', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' });
  }

  async createRecord(): Promise<void> {
    if (this.saving()) return;
    this.saving.set(true);
    this.formError.set(null);

    try {
      const record = await this.api.post<MedicalRecord>('/api/medical-records', {
        appointmentId: this.appointmentId(),
        chiefComplaint: this.draft.chiefComplaint,
        symptoms: this.draft.symptoms || null,
        diagnosis: this.draft.diagnosis || null,
        icd10Codes: this.draft.icd10 ? [this.draft.icd10] : [],
        treatmentPlan: this.draft.treatmentPlan || null,
        vitals: {
          bpSystolic: this.draft.bpSystolic, bpDiastolic: this.draft.bpDiastolic, pulse: this.draft.pulse,
          temperatureC: this.draft.temperatureC, spo2: this.draft.spo2,
          heightCm: this.draft.heightCm, weightKg: this.draft.weightKg
        }
      });
      this.record.set(record);
      await this.refreshAppointment();
    } catch (error) {
      this.formError.set(readError(error));
    } finally {
      this.saving.set(false);
    }
  }

  async addPrescription(): Promise<void> {
    const note = this.record();
    if (!note || this.saving()) return;
    this.saving.set(true);
    this.rxMessage.set(null);

    try {
      await this.api.post('/api/prescriptions', {
        medicalRecordId: note.id,
        items: [{ ...this.rxDraft, form: 'Tablet' }]
      });
      this.rxMessage.set('Prescription issued and sent to the pharmacy.');
      this.rxDraft = { medicineName: '', dosage: '', frequency: 'OnceDaily', durationDays: 5, quantity: 10 };
    } catch (error) {
      this.rxMessage.set(readError(error));
    } finally {
      this.saving.set(false);
    }
  }

  async orderLabs(): Promise<void> {
    const note = this.record();
    if (!note || this.saving()) return;
    this.saving.set(true);
    this.labMessage.set(null);

    try {
      const codes = this.labCodes.split(',').map((code) => code.trim().toUpperCase()).filter(Boolean);
      await this.api.post<LabOrder>('/api/lab/orders', {
        medicalRecordId: note.id,
        patientId: note.patientId,
        priority: 'Routine',
        testCodes: codes
      });
      this.labMessage.set('Order sent to the laboratory.');
      this.labCodes = '';
      this.labOrders.set(await this.api.get<LabOrder[]>('/api/lab/orders', { patientId: note.patientId, pageSize: 10 }));
    } catch (error) {
      this.labMessage.set(readError(error));
    } finally {
      this.saving.set(false);
    }
  }

  private async refreshAppointment(): Promise<void> {
    this.appointment.set(await this.api.get<Appointment>(`/api/appointments/${this.appointmentId()}`));
  }

  private async load(): Promise<void> {
    this.loading.set(true);

    try {
      const visit = await this.api.get<Appointment>(`/api/appointments/${this.appointmentId()}`);
      this.appointment.set(visit);

      const records = await this.api.get<MedicalRecord[]>(`/api/patients/${visit.patientId}/medical-records`);
      this.record.set(records.find((record) => record.appointmentId === visit.id) ?? null);

      const tests = await this.api.get<{ code: string }[]>('/api/lab/tests');
      this.catalogue.set(tests.map((test) => test.code));

      this.labOrders.set(await this.api.get<LabOrder[]>('/api/lab/orders', { patientId: visit.patientId, pageSize: 10 }));
    } catch {
      this.error.set('Could not open this encounter.');
    } finally {
      this.loading.set(false);
    }
  }
}
