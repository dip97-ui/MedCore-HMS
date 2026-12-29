import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import { LabOrder } from '../core/models';
import { readError } from './patients.page';

@Component({
  selector: 'mc-lab',
  standalone: true,
  imports: [FormsModule],
  template: `
    <section class="card panel">
      <div class="spread">
        <div class="row wrap">
          <div>
            <label for="status">Status</label>
            <select id="status" [ngModel]="status()" (ngModelChange)="onStatus($event)">
              <option value="">All</option>
              @for (option of statuses; track option) { <option [value]="option">{{ option }}</option> }
            </select>
          </div>
        </div>
      </div>

      @if (loading()) {
        <div class="stack">@for (i of [1,2,3]; track i) { <div class="skeleton"></div> }</div>
      } @else if (error()) {
        <div class="banner error" role="alert">{{ error() }}</div>
      } @else if (orders().length === 0) {
        <div class="empty"><strong>No lab orders</strong><p class="small muted">Orders raised by doctors appear here.</p></div>
      } @else {
        <table>
          <thead><tr><th>Patient</th><th>Tests</th><th>Priority</th><th>Status</th><th>Ordered</th><th></th></tr></thead>
          <tbody>
            @for (order of orders(); track order.id) {
              <tr>
                <td>{{ order.patientName }}</td>
                <td class="small">{{ testNames(order) }}</td>
                <td><span class="pill" [class.warn]="order.priority !== 'Routine'">{{ order.priority }}</span></td>
                <td><span class="pill" [class.ok]="order.status === 'Approved'">{{ order.status }}</span></td>
                <td class="small muted">{{ clock(order.orderedAt) }}</td>
                <td class="actions">
                  @if (auth.can('lab:write') && order.status === 'Ordered') {
                    <button type="button" class="ghost small" (click)="collect(order)">Collect sample</button>
                  }
                  @if (auth.can('lab:write') && order.status !== 'Approved' && order.status !== 'Ordered') {
                    <button type="button" class="ghost small" (click)="openResults(order)">Enter results</button>
                  }
                  @if (auth.can('lab:approve') && order.status === 'ResultReady') {
                    <button type="button" class="ghost small" (click)="approve(order)">Approve</button>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
      }

      @if (active(); as order) {
        <form class="form" (ngSubmit)="saveResults()" #form="ngForm" novalidate>
          <h3>Results for {{ order.patientName }}</h3>
          @for (item of order.items; track item.id) {
            <div class="row result-row">
              <span class="test">{{ item.testName }}</span>
              <input [name]="'value-' + item.id" [(ngModel)]="values[item.id]" placeholder="Value" />
            </div>
          }
          @if (message()) { <div class="banner info">{{ message() }}</div> }
          <div class="row">
            <button type="submit" [disabled]="saving() || !form.valid">{{ saving() ? 'Saving...' : 'Save results' }}</button>
            <button type="button" (click)="markReady(order)" [disabled]="saving()">Mark ready for approval</button>
          </div>
        </form>
      }
    </section>
  `,
  styles: [
    `
      .panel { padding: 1.1rem 1.25rem; display: grid; gap: 1rem; }
      .empty { padding: 2rem 0; text-align: center; display: grid; gap: 0.35rem; }
      .actions { display: flex; gap: 0.5rem; justify-content: flex-end; flex-wrap: wrap; }
      .form { display: grid; gap: 0.9rem; border-top: 1px solid var(--ink-100); padding-top: 1rem; }
      .result-row { display: grid; grid-template-columns: 1fr 1fr; gap: 0.75rem; }
      .test { align-self: center; font-size: 0.9375rem; }
      .wrap { flex-wrap: wrap; }
      select { width: auto; min-width: 150px; }
    `
  ]
})
export class LabPage {
  private readonly api = inject(ApiService);
  readonly auth = inject(AuthService);

  readonly statuses = ['Ordered', 'SampleCollected', 'Processing', 'ResultReady', 'Approved'];
  readonly orders = signal<LabOrder[]>([]);
  readonly active = signal<LabOrder | null>(null);
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly status = signal('');

  values: Record<string, string> = {};

  constructor() {
    void this.load();
  }

  onStatus(value: string): void {
    this.status.set(value);
    void this.load();
  }

  testNames(order: LabOrder): string {
    return order.items.map((item) => item.testName).join(', ');
  }

  clock(value: string): string {
    return new Date(value).toLocaleString('en-IN', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' });
  }

  openResults(order: LabOrder): void {
    this.active.set(order);
    this.values = {};
    this.message.set(null);
  }

  async collect(order: LabOrder): Promise<void> {
    this.message.set(null);
    try {
      await this.api.post(`/api/lab/orders/${order.id}/collect`);
      await this.load();
    } catch (error) {
      this.message.set(readError(error));
    }
  }

  async saveResults(): Promise<void> {
    const order = this.active();
    if (!order || this.saving()) return;
    this.saving.set(true);
    this.message.set(null);

    try {
      for (const item of order.items) {
        const value = this.values[item.id];
        if (!value) continue;
        await this.api.post(`/api/lab/orders/${order.id}/results`, { labOrderItemId: item.id, value });
      }
      this.message.set('Results saved.');
      await this.load();
    } catch (error) {
      this.message.set(readError(error));
    } finally {
      this.saving.set(false);
    }
  }

  async markReady(order: LabOrder): Promise<void> {
    this.message.set(null);
    try {
      await this.api.post(`/api/lab/orders/${order.id}/ready`);
      this.message.set('Marked ready for approval.');
      this.active.set(null);
      await this.load();
    } catch (error) {
      this.message.set(readError(error));
    }
  }

  async approve(order: LabOrder): Promise<void> {
    this.message.set(null);
    try {
      await this.api.post(`/api/lab/orders/${order.id}/approve`);
      this.message.set('Report approved and released to the patient.');
      await this.load();
    } catch (error) {
      this.message.set(readError(error));
    }
  }

  private async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      this.orders.set(
        await this.api.get<LabOrder[]>('/api/lab/orders', { status: this.status() || undefined, pageSize: 30 })
      );
    } catch {
      this.error.set('Could not load lab orders.');
    } finally {
      this.loading.set(false);
    }
  }
}
