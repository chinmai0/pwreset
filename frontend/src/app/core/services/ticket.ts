import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { map } from 'rxjs';
import { API_BASE } from './api-base';

interface ResetRequestResponse {
  id: string;
  status: string;
  expiresAtUtc?: string;
  passwordRetrievalExpiresAtUtc?: string;
}

@Injectable({ providedIn: 'root' })
export class TicketService {
  constructor(private http: HttpClient) {}

  createTicket(userEmail: string, supervisorEmail: string) {
    // Use backend ResetRequest endpoint. Returns 201 with { id, status, ... }
    return this.http
      .post<ResetRequestResponse>(`${API_BASE}/reset/request`, { userEmail })
      .pipe(map((res: ResetRequestResponse) => ({ ok: res.status === 'PendingApproval' || res.status === 'Approved', ticketId: res.id })));
  }

  ticketStatus(ticketId: string) {
    return this.http.get<{ id: string; status: string; requestedAtUtc: string; expiresAtUtc: string }>(
      `${API_BASE}/reset/${encodeURIComponent(ticketId)}/status`
    );
  }
}
