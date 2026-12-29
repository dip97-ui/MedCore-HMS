import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import { Invoice } from '../core/models';
import { readError } from './patients.page';

@Component({
  selector: 'mc-invoices',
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
      } @else if (invoices().length === 0) {
        <div class="empty"><strong>No invoices</strong><p class="small muted">Invoices raised at the front desk appear here.</p></div>
      } @else {
        <table>
          <thead><tr><th>Invoice</th><th>Patient</th><th>Status</th><th class="num">Total</th><th class="num">Balance</th><th></th></tr></thead>
          <tbody>
            @for (invoice of invoices(); track invoice.id) {
              <tr>
                <td>{{ invoice.invoiceNo }}</td>
                <td>{{ invoice.patientName }}</td>
                <td><span class="pill" [class.ok]="invoice.status === 'Paid'" [class.warn]="invoice.status === 'PartiallyPaid'">{{ invoice.status }}</span></td>
                <td class="num">{{ money(invoice.total) }}</td>
                <td class="num">{{ money(invoice.balance) }}</td>
                <td class="actions">
                  @if (invoice.status === 'Draft' && auth.can('billing:write')) {
                    <button type="button" class="ghost small" (click)="issue(invoice)">Issue</button>
                  }
                  @if (invoice.status !== 'Draft' && invoice.status !== 'Paid' && invoice.status !== 'Cancelled' && auth.can('payments:write')) {
                    <button type="button" class="ghost small" (click)="pay(invoice)">Record payment</button>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
      }
      @if (message()) { <div class="banner info">{{ message() }}</div> }
    </section>
  `,
  styles: [
    `
      .panel { padding: 1.1rem 1.25rem; display: grid; gap: 1rem; }
      .empty { padding: 2rem 0; text-align: center; display: grid; gap: 0.35rem; }
      .actions { display: flex; gap: 0.5rem; justify-content: flex-end; }
      .num { text-align: right; font-variant-numeric: tabular-nums; }
      .wrap { flex-wrap: wrap; }
      select { width: auto; min-width: 140px; }
    `
  ]
})
export class InvoicesPage {
  private readonly api = inject(ApiService);
  readonly auth = inject(AuthService);

  readonly statuses = ['Draft', 'Issued', 'PartiallyPaid', 'Paid', 'Cancelled'];
  readonly invoices = signal<Invoice[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly status = signal('');

  constructor() {
    void this.load();
  }

  onStatus(value: string): void {
    this.status.set(value);
    void this.load();
  }

  money(value: number): string {
    return new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 0 }).format(value);
  }

  async issue(invoice: Invoice): Promise<void> {
    this.message.set(null);
    try {
      await this.api.post(`/api/invoices/${invoice.id}/issue`);
      this.message.set(`${invoice.invoiceNo} issued.`);
      await this.load();
    } catch (error) {
      this.message.set(readError(error));
    }
  }

  async pay(invoice: Invoice): Promise<void> {
    this.message.set(null);
    try {
      await this.api.post(`/api/invoices/${invoice.id}/payments`, { provider: 'Cash', amount: invoice.balance });
      this.message.set(`Payment recorded against ${invoice.invoiceNo}.`);
      await this.load();
    } catch (error) {
      this.message.set(readError(error));
    }
  }

  private async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      this.invoices.set(
        await this.api.get<Invoice[]>('/api/invoices', { status: this.status() || undefined, pageSize: 30 })
      );
    } catch {
      this.error.set('Could not load invoices.');
    } finally {
      this.loading.set(false);
    }
  }
}
