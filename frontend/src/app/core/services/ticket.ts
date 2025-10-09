import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { getApiBase } from './api-base';
import { 
  ResetRequestDto, 
  ResetResponseDto, 
  CreateTicketResult, 
  TicketStatusResult,
  StatusDto
} from '../models/reset.model';

@Injectable({ providedIn: 'root' })
export class TicketService {
  constructor(private http: HttpClient) {}

  /**
   * Maps to POST /api/reset/request
   * Returns ok plus either ticket id (pending) or retrieval expiry when approved
   */
  createTicket(userEmail: string, _supervisorEmail: string): Observable<CreateTicketResult> {
    const base = getApiBase();
    const body: ResetRequestDto = { userEmail };
    
    return this.http
      .post<ResetResponseDto>(`${base}/reset/request`, body)
      .pipe(
        map(res => {
          const approved = res.status?.toLowerCase() === 'approved';
          return {
            ok: true,
            ticketId: res.id,
            approved,
            passwordRetrievalExpiresAtUtc: res.passwordRetrievalExpiresAtUtc,
            message: undefined
          };
        })
      );
  }

  /**
   * Maps to GET /api/reset/{id}/status
   */
  ticketStatus(ticketId: string): Observable<TicketStatusResult> {
    const base = getApiBase();
    return this.http
      .get<StatusDto>(`${base}/reset/${encodeURIComponent(ticketId)}/status`)
      .pipe(map(res => ({ status: res.status, details: res })));
  }

  /**
   * DEV ONLY: Manually approve a pending request for testing
   * Maps to POST /api/dev/approve
   */
  devApproveRequest(requestId: string, userEmail: string): Observable<{ ok: boolean; message?: string }> {
    const base = getApiBase();
    const body = { requestId, userEmail };
    
    return this.http
      .post<{ id: string; status: string; message: string }>(`${base}/dev/approve`, body)
      .pipe(
        map(res => ({
          ok: true,
          message: res.message
        }))
      );
  }
}
