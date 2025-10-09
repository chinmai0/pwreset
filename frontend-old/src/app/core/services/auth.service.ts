import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class AuthService {
  constructor(private http: HttpClient) {}

  validateUser(email: string) {
    return firstValueFrom(
      this.http.post<{ valid: boolean }>('http://localhost:7071/api/validate-user', { email })
    );
  } // ✅ This closing brace was missing
}