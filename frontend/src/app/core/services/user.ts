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
import { getApiBase } from './api-base';
import { User, UserValidationResult } from '../models/user.model';

@Injectable({ providedIn: 'root' })
export class UserService {
  constructor(private http: HttpClient) {}

  /**
   * Backend exposes GET /api/users/{email}
   * Returns typed UserValidationResult
   */
  validateUser(email: string): Observable<UserValidationResult> {
    const base = getApiBase();
    return this.http
      .get<User>(`${base}/users/${encodeURIComponent(email)}`)
      .pipe(map(user => ({ ok: true, user })));
  }

  /** Stub kept for future use; backend doesn't expose this in current snapshot. */
  validateSupervisor(_userEmail: string, _supervisorEmail: string): Observable<{ ok: boolean; message?: string }> {
    return new Observable(sub => {
      sub.next({ ok: true });
      sub.complete();
    });
  }
}