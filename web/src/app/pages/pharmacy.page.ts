import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import { Medicine } from '../core/models';
import { readError } from './patients.page';

@Component({
  selector: 'mc-pharmacy',
  standalone: true,
  imports: [FormsModule],
  template: `
    <section class="card panel">
      <div class="spread">
        <div class="row wrap">
          <input class="search" type="search" placeholder="Search medicines" [ngModel]="search()" (ngModelChange)="onSearch($event)" aria-label="Search medicines" />
          <label class="toggle">
            <input type="checkbox" [ngModel]="lowStockOnly()" (ngModelChange)="onLowStock($event)" />
            Low stock only
          </label>
        </div>
        @if (selected() && auth.can('pharmacy:write')) {
          <button class="primary" type="button" (click)="toggleBatch()">{{ showBatch() ? 'Close' : 'Receive batch' }}</button>
        }
      </div>

      @if (selected() && showBatch()) {
        <form class="form" (ngSubmit)="receiveBatch()" #form="ngForm" novalidate>
          <h3>Receive a batch of {{ selected()?.name }}</h3>
          <div class="fields">
            <div><label for="batchNo">Batch number</label><input id="batchNo" name="batchNo" required [(ngModel)]="batch.batchNo" /></div>
            <div><label for="expiry">Expiry date</label><input id="expiry" name="expiry" type="date" required [(ngModel)]="batch.expiryDate" /></div>
            <div><label for="quantity">Quantity</label><input id="quantity" name="quantity" type="number" min="1" required [(ngModel)]="batch.quantity" /></div>
            <div><label for="mrp">MRP (₹)</label><input id="mrp" name="mrp" type="number" step="0.01" [(ngModel)]="batch.mrp" /></div>
          </div>
          @if (message()) { <div class="banner info">{{ message() }}</div> }
          <button class="primary" type="submit" [disabled]="saving() || !form.valid">{{ saving() ? 'Saving...' : 'Receive' }}</button>
        </form>
      }

      @if (loading()) {
        <div class="stack">@for (i of [1,2,3,4]; track i) { <div class="skeleton"></div> }</div>
      } @else if (error()) {
        <div class="banner error" role="alert">{{ error() }}</div>
      } @else if (medicines().length === 0) {
        <div class="empty"><strong>No medicines match</strong><p class="small muted">Adjust the search or clear the low-stock filter.</p></div>
      } @else {
        <table>
          <thead><tr><th>Medicine</th><th>Form</th><th class="num">In stock</th><th class="num">Reorder at</th><th>Nearest expiry</th><th></th></tr></thead>
          <tbody>
            @for (medicine of medicines(); track medicine.id) {
              <tr>
                <td>{{ medicine.name }} <span class="small muted">{{ medicine.strength }}</span></td>
                <td class="small">{{ medicine.form }}</td>
                <td class="num">{{ medicine.totalQuantity }}</td>
                <td class="num">{{ medicine.reorderLevel }}</td>
                <td class="small">{{ medicine.nearestExpiry ?? '—' }}</td>
                <td class="actions">
                  <span class="pill" [class.warn]="medicine.lowStock" [class.bad]="medicine.totalQuantity === 0">
                    {{ medicine.lowStock ? 'Low stock' : 'In stock' }}
                  </span>
                  @if (auth.can('pharmacy:write')) {
                    <button type="button" class="ghost small" (click)="select(medicine)">Batch</button>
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
      .search { width: min(320px, 100%); }
      .toggle { display: flex; align-items: center; gap: 0.4rem; font-size: 0.875rem; color: var(--ink-700); margin: 0; }
      .toggle input { width: auto; }
      .form { display: grid; gap: 0.9rem; border-top: 1px solid var(--ink-100); padding-top: 1rem; }
      .fields { display: grid; gap: 0.9rem; grid-template-columns: repeat(auto-fit, minmax(160px, 1fr)); }
      .empty { padding: 2rem 0; text-align: center; display: grid; gap: 0.35rem; }
      .actions { display: flex; gap: 0.5rem; justify-content: flex-end; align-items: center; }
      .num { text-align: right; font-variant-numeric: tabular-nums; }
      .wrap { flex-wrap: wrap; }
    `
  ]
})
export class PharmacyPage {
  private readonly api = inject(ApiService);
  readonly auth = inject(AuthService);

  readonly medicines = signal<Medicine[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly search = signal('');
  readonly lowStockOnly = signal(false);
  readonly selected = signal<Medicine | null>(null);
  readonly showBatch = signal(false);
  readonly saving = signal(false);

  batch = { batchNo: '', expiryDate: '', quantity: 50, mrp: 0 };

  private timer?: ReturnType<typeof setTimeout>;

  constructor() {
    void this.load();
  }

  onSearch(value: string): void {
    this.search.set(value);
    clearTimeout(this.timer);
    this.timer = setTimeout(() => void this.load(), 250);
  }

  onLowStock(value: boolean): void {
    this.lowStockOnly.set(value);
    void this.load();
  }

  select(medicine: Medicine): void {
    this.selected.set(medicine);
    this.showBatch.set(true);
    this.message.set(null);
  }

  toggleBatch(): void {
    this.showBatch.set(!this.showBatch());
  }

  async receiveBatch(): Promise<void> {
    const medicine = this.selected();
    if (!medicine || this.saving()) return;
    this.saving.set(true);
    this.message.set(null);

    try {
      await this.api.post(`/api/pharmacy/medicines/${medicine.id}/batches`, {
        batchNo: this.batch.batchNo,
        expiryDate: this.batch.expiryDate,
        quantity: Number(this.batch.quantity),
        unitCost: Number(this.batch.mrp) * 0.7,
        mrp: Number(this.batch.mrp)
      });
      this.message.set('Batch received into stock.');
      this.batch = { batchNo: '', expiryDate: '', quantity: 50, mrp: 0 };
      this.showBatch.set(false);
      await this.load();
    } catch (error) {
      this.message.set(readError(error));
    } finally {
      this.saving.set(false);
    }
  }

  private async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      this.medicines.set(
        await this.api.get<Medicine[]>('/api/pharmacy/medicines', {
          search: this.search(),
          lowStockOnly: this.lowStockOnly(),
          pageSize: 50
        })
      );
    } catch {
      this.error.set('Could not load pharmacy stock.');
    } finally {
      this.loading.set(false);
    }
  }
}
