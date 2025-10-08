import { Component } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { MaskEmailPipe } from '../../shared/pipes/mask-email.pipe';
import { AutoFocusDirective } from '../../shared/directives/auto-focus';
import { UserService } from '../../core/services/user';
import { PageHeaderComponent } from '../../shared/components/page-header';
import { AlertComponent } from '../../shared/components/alert';

@Component({
  standalone: true,
  selector: 'app-email-confirm',
  imports: [
    CommonModule,
    RouterLink,
    FormsModule,
    MaskEmailPipe,
    AutoFocusDirective,
    PageHeaderComponent,
    AlertComponent
  ],
  templateUrl: './email-confirm.html',
  styleUrls: ['./email-confirm.css']
})
export class EmailConfirmComponent {
  email = '';
  message = '';

  constructor(private router: Router, private users: UserService) {
    this.email = this.router.getCurrentNavigation()?.extras?.state?.['email'] ?? '';
  }

  validate() {
    this.users.validateUser(this.email).subscribe({
      next: (res: { ok: boolean; user?: any; message?: string }) => {
        if (res.ok) {
          (window as any).toast?.('User found. Asking for supervisor email next.');
          this.router.navigate(['/status'], { state: { userEmail: this.email } });
        } else {
          this.message = res.message ?? 'User not found.';
        }
      },
      error: (err: any) => {
        console.error(err);
        this.message = 'Server error';
      }
    });
  }
}