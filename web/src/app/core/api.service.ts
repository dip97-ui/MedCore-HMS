import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Envelope } from './models';

/**
 * Thin typed wrapper over the API. Every endpoint answers with the same
 * envelope, so unwrapping lives here and the pages only see data.
 */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  async get<T>(url: string, params?: Record<string, string | number | boolean | undefined | null>): Promise<T> {
    const response = await firstValueFrom(
      this.http.get<Envelope<T>>(url, { params: toParams(params) })
    );
    return response.data;
  }

  /** Paged endpoints: data plus the page metadata the API returns alongside it. */
  async getPage<T>(
    url: string,
    params?: Record<string, string | number | boolean | undefined | null>
  ): Promise<{ items: T; meta: { page: number; limit: number; total: number; totalPages: number } }> {
    const response = await firstValueFrom(
      this.http.get<Envelope<T>>(url, { params: toParams(params) })
    );
    return {
      items: response.data,
      meta: response.meta ?? { page: 1, limit: response.data instanceof Array ? response.data.length : 0, total: 0, totalPages: 1 }
    };
  }

  async post<T>(url: string, body: unknown = {}): Promise<T> {
    const response = await firstValueFrom(this.http.post<Envelope<T>>(url, body));
    return response.data;
  }

  async patch<T>(url: string, body: unknown = {}): Promise<T> {
    const response = await firstValueFrom(this.http.patch<Envelope<T>>(url, body));
    return response.data;
  }

  async put<T>(url: string, body: unknown = {}): Promise<T> {
    const response = await firstValueFrom(this.http.put<Envelope<T>>(url, body));
    return response.data;
  }
}

function toParams(values?: Record<string, string | number | boolean | undefined | null>): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(values ?? {})) {
    if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
  }
  return params;
}
