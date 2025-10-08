// import { Injectable } from '@angular/core';
// import { HttpClient } from '@angular/common/http';

// @Injectable({ providedIn: 'root' })
// export class UserService {
//   constructor(private http: HttpClient) {}

//   validateUser(email: string) {
//     return this.http.post<{ ok: boolean; user?: any; message?: string }>(
//       '/api/validate-user', { email }
//     );
//   }

//   validateSupervisor(userEmail: string, supervisorEmail: string) {
//     return this.http.post<{ ok: boolean; message?: string }>(
//       '/api/validate-supervisor', { userEmail, supervisorEmail }
//     );
//   }
// }

// import { Injectable } from '@angular/core';
// import { HttpClient } from '@angular/common/http';
// import { Observable } from 'rxjs';

// @Injectable({ providedIn: 'root' })
// export class UserService {
//   constructor(private http: HttpClient) {}

//   validateUser(email: string): Observable<{ ok: boolean; user?: any; message?: string }> {
//     return this.http.post<{ ok: boolean; user?: any; message?: string }>(
//       'http://localhost:7071/api/validate-user',
//       { email }
//     );
//   }

//   validateSupervisor(userEmail: string, supervisorEmail: string): Observable<{ ok: boolean; message?: string }> {
//     return this.http.post<{ ok: boolean; message?: string }>(
//       'http://localhost:7071/api/validate-supervisor',
//       { userEmail, supervisorEmail }
//     );
//   }
// }


// import { Injectable } from '@angular/core';
// import { HttpClient } from '@angular/common/http';
// import { Observable } from 'rxjs';
// import { environment } from '../../../environments/environment';

// @Injectable({ providedIn: 'root' })
// export class UserService {
//   {}

//   validateUser(email: string): Observable<{ ok: boolean; user?: any; message?: string }> {
//     return this.http.post<{ ok: boolean; user?: any; message?: string }>(
//       `${environment.apiBase}/validate-user`,
//       { email }
//     );
//   }

//   validateSupervisor(userEmail: string, supervisorEmail: string): Observable<{ ok: boolean; message?: string }> {
//     return this.http.post<{ ok: boolean; message?: string }>(
//       `${ }
//     );
//   }
// }

// import { Injectable } from '@angular/core';
// import { HttpClient } from '@angular/common/http';
// import { Observable } from 'rxjs';
// import { environment } from 'environments/environment';

// @Injectable({ providedIn: 'root' })
// export class UserService {
//   constructor(private http: HttpClient) {}

//   validateUser(email: string): Observable<{ ok: boolean; user?: any; message?: string }> {
//     return this.http.post<{ ok: boolean; user?: any; message?: string }>(
//       `${environment.apiBase}/validate-user`,
//       { email }
//     );
//   supervisorEmail: string): Observable<{ ok: boolean; message?: string }> {
//     return this.http.post<{ ok: boolean; message?: string }>(
//       `${environment.apiBase}/validate-supervisor`,
//       { userEmail, supervisorEmail }
//     );
//   }
// }

import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { API_BASE } from './api-base';

interface UserDto {
  email: string;
  firstName?: string;
  lastName?: string;
  supervisorEmail: string;
  secondaryEmail?: string;
  department?: string;
}

@Injectable({ providedIn: 'root' })
export class UserService {
  constructor(private http: HttpClient) {}

  validateUser(email: string): Observable<{ ok: boolean; user?: any; message?: string }> {
    // Calls backend GET /api/users/{email}. If found, maps to ok:true.
    return this.http
      .get<UserDto>(`${API_BASE}/users/${encodeURIComponent(email)}`)
      .pipe(map((user: UserDto) => ({ ok: true, user })));
  }

  validateSupervisor(userEmail: string, supervisorEmail: string): Observable<{ ok: boolean; message?: string }> {
    // Placeholder: not implemented on backend in this repo; assume true for MVP
    return this.http
      .get(`${API_BASE}/healthz`, { responseType: 'text' as const })
      .pipe(map(() => ({ ok: true })));
  }
}