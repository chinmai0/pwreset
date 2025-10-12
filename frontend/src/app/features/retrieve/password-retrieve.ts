import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HttpClient } from '@angular/common/http';
import { PageHeaderComponent } from '../../shared/components/page-header';
import { AlertComponent } from '../../shared/components/alert';
import { environment } from 'environments/environment';

@Component({
  selector: 'app-password-retrieve',
  standalone: true,
  imports: [CommonModule, RouterLink, PageHeaderComponent, AlertComponent],
  templateUrl: './password-retrieve.html',
  styleUrls: ['./password-retrieve.css']
})
export class PasswordRetrieveComponent implements OnInit {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private http = inject(HttpClient);

  requestId = '';
  password = '';
  loading = true;
  error = '';
  success = false;
  passwordVisible = false;
  expiresAt: string | null = null;

  ngOnInit(): void {
    const id = this.route.snapshot.paramMap.get('id');
    if (!id) {
      this.error = 'Invalid retrieval link - missing request ID';
      this.loading = false;
      return;
    }

    this.requestId = id;
    this.fetchPassword();
  }

  private fetchPassword(): void {
    const apiBase = environment.production ? '/api' : 'http://localhost:7071/api';
    const url = `${apiBase}/reset/${this.requestId}/password`;

    this.http.get<{ password: string }>(url).subscribe({
      next: (res) => {
        this.password = res.password;
        this.success = true;
        this.loading = false;
        this.passwordVisible = true; // Show password immediately since it's one-time use
      },
      error: (err) => {
        console.error(err);
        this.loading = false;
        
        if (err.status === 404) {
          this.error = 'Password request not found. The link may be invalid.';
        } else if (err.status === 410) {
          this.error = err.error?.error || 'This password has already been retrieved or the link has expired.';
        } else if (err.status === 400) {
          this.error = err.error?.error || 'No password is available for this request yet.';
        } else {
          this.error = 'An error occurred while retrieving your password. Please try again or contact IT support.';
        }
      }
    });
  }

  copyPassword(): void {
    if (!this.password) return;
    
    navigator.clipboard.writeText(this.password).then(() => {
      (window as any).toast?.('Password copied to clipboard');
    }).catch(() => {
      (window as any).toast?.('Failed to copy password');
    });
  }

  togglePasswordVisibility(): void {
    this.passwordVisible = !this.passwordVisible;
  }
}


