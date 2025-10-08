import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { map } from 'rxjs';
import { getApiBase } from './api-base';

@Injectable({ providedIn: 'root' })
export class TicketService {
  constructor(private http: HttpClient) {}

  // Maps to POST /api/reset/request
  // Returns ok plus either ticket id (pending) or retrieval expiry when approved
  createTicket(userEmail: string, _supervisorEmail: string) {
    const base = getApiBase();
    return this.http
      .post<{ id: string; status: string; expiresAtUtc?: string; passwordRetrievalExpiresAtUtc?: string }>(
        `${base}/reset/request`,
        { userEmail }
      )
      .pipe(
        map(res => {
          const approved = res.status?.toLowerCase() === 'approved';
          return {
            ok: true,
            ticketId: res.id,
            approved,
            passwordRetrievalExpiresAtUtc: res.passwordRetrievalExpiresAtUtc,
            message: undefined
          } as {
            ok: boolean;
            ticketId?: string;
            approved?: boolean;
            passwordRetrievalExpiresAtUtc?: string;
            message?: string;
          };
        })
      );
  }

  // Maps to GET /api/reset/{id}/status
  ticketStatus(ticketId: string) {
    const base = getApiBase();
    return this.http
      .get<{ status: string; [k: string]: any }>(`${base}/reset/${encodeURIComponent(ticketId)}/status`)
      .pipe(map(res => ({ status: res.status, details: res })));
  }
}
