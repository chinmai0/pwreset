import { Component, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { PageHeaderComponent } from '../../shared/components/page-header';
import { AppStateService } from '../../core/services/app-state.service';
import { AlertComponent } from '../../shared/components/alert';

@Component({
  standalone: true,
  imports: [CommonModule, RouterLink, PageHeaderComponent, AlertComponent],
  template: `
    <app-page-header
      title="Home"
      subtitle="Password reset with supervisor approval"
      help="After you provide your email, you can either make a new password reset request or check the status and get your password if already approved.">
      <a routerLink="/request" class="btn btn--primary">Get Started</a>
    </app-page-header>
    <section class="card center" style="min-height:36dvh;">
      <div class="stack" style="text-align:center; max-width:680px;">
        <h2>Password Reset Service</h2>
        
        <!-- Show existing session info if available -->
        <app-alert *ngIf="appState.hasUserEmail()" type="info" class="mt-3">
          <strong>🔄 Session Found</strong>
          <div class="mt-2">
            You have an active session for: <strong>{{ appState.userEmail() }}</strong>
          </div>
          <div class="mt-2" *ngIf="appState.ticketId()">
            Request ID: <strong>{{ appState.ticketId() }}</strong>
          </div>
          <div class="row center mt-3">
            <a routerLink="/status" class="btn btn--primary">Continue to Status</a>
            <button class="btn btn--ghost" (click)="clearState()">Start Fresh</button>
          </div>
        </app-alert>

        <p class="help" style="font-size: 15px; line-height: 1.6;">
          <strong>How it works:</strong><br>
          1. Provide your work email (voice or text)<br>
          2. Choose to request a new password reset or check an existing request<br>
          3. For new requests: Your supervisor will be notified for approval<br>
          4. Once approved: You'll receive a secure one-time link via email
        </p>
        
        <a routerLink="/request" class="btn btn--primary mt-4">
          {{ appState.hasUserEmail() ? 'New Request' : 'Get Started' }}
        </a>
      </div>
    </section>
  `
})
export class LandingComponent {
  appState = inject(AppStateService);

  clearState(): void {
    this.appState.clear();
  }
}