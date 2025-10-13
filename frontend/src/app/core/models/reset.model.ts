export interface ResetRequestDto {
  userEmail: string;
}

export interface ResetResponseDto {
  id: string;
  status: string;
  expiresAtUtc?: string;
  passwordRetrievalExpiresAtUtc?: string;
  rawToken?: string;
}

export interface StatusDto {
  id: string;
  status: string;
  requestedAtUtc: string;
  expiresAtUtc: string;
  passwordRetrievalExpiresAtUtc?: string;
}

export interface CreateTicketResult {
  ok: boolean;
  ticketId?: string;
  approved?: boolean;
  passwordRetrievalExpiresAtUtc?: string;
  message?: string;
}

export interface TicketStatusResult {
  status: string;
  details: any;
}

