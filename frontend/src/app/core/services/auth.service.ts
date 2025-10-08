import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { getApiBase } from './api-base';

@Injectable({ providedIn: 'root' })
export class AuthService {
  constructor(private http: HttpClient) {}

  validateUser(email: string) {
    const base = getApiBase();
    return firstValueFrom(
      this.http.post<{ valid: boolean }>(`${base}/validate-user`, { email })
    );
  } // ✅ This closing brace was missing
}