import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';

@Injectable({ providedIn: 'root' })
export class TicketService {
  constructor(private http: HttpClient) {}

  createTicket(userEmail: string, supervisorEmail: string) {
    return this.http.post<{ ok: boolean; ticketId?: string; message?: string }>(
      '/api/create-ticket', { userEmail, supervisorEmail }
    );
  }

  ticketStatus(ticketId: string) {
    return this.http.get<{ status: string; details?: any }>(`/api/ticket-status/${ticketId}`);
  }
}
