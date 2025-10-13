import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { TicketService } from '../../core/services/ticket';
import { PageHeaderComponent } from '../../shared/components/page-header';
import { AlertComponent } from '../../shared/components/alert';
import { AppStateService } from '../../core/services/app-state.service';
import { ToastService } from '../../core/services/toast.service';
import { environment } from 'environments/environment';

@Component({
  selector: 'app-ticket-stepper',
  standalone: true,
  imports: [
    CommonModule,
    RouterLink,
    FormsModule,
    PageHeaderComponent,
    AlertComponent
  ],
  templateUrl: './ticket-stepper.html',
  styleUrls: ['./ticket-stepper.css']
})
export class TicketStepperComponent implements OnInit {
  private router = inject(Router);
  private tickets = inject(TicketService);
  private appState = inject(AppStateService);
  private toast = inject(ToastService);

  ticketId = '';
  userEmail = '';
  message = '';
  approved = false;
  retrievalExpiresAt: string | null = null;
  submitBusy = false;
  bypassBusy = false;
  isDev = !environment.production;
  fromRequest = false; // True if user just created a request and was redirected here

  ngOnInit(): void {
    // Priority: navigation state > app state service (for persistence)
    const nav = this.router.getCurrentNavigation();
    const fromNav = nav?.extras?.state?.['userEmail'] ?? '';
    const ticketFromNav = nav?.extras?.state?.['ticketId'] ?? '';
    const fromRequestFlag = nav?.extras?.state?.['fromRequest'] ?? false;
    
    // Get persisted state from AppStateService
    const fromState = this.appState.userEmail() || '';
    const ticketFromState = this.appState.ticketId() || '';
    const statusFromState = this.appState.requestStatus() || '';
    
    // Use navigation state first, fall back to persisted state
    this.userEmail = fromNav || fromState;
    this.fromRequest = fromRequestFlag;
    
    // If we have ticket info from navigation or state, display it
    if (ticketFromNav || ticketFromState) {
      this.ticketId = ticketFromNav || ticketFromState;
      this.approved = statusFromState === 'approved';
      
      // Auto-fetch status if coming from a request or if we have persisted state
      if (this.fromRequest || ticketFromState) {
        this.fetchStatus();
      }
    }
  }

  /**
   * Fetch status of an existing ticket
   */
  fetchStatus(): void {
    if (!this.ticketId || this.submitBusy) return;
    this.submitBusy = true;
    this.message = '';

    this.tickets.ticketStatus(this.ticketId).subscribe({
      next: (res) => {
        const status = res.status?.toLowerCase() || '';
        this.approved = status === 'approved';
        
        // Update retrieval expiry time if available
        if (res.details?.passwordRetrievalExpiresAtUtc) {
          this.retrievalExpiresAt = res.details.passwordRetrievalExpiresAtUtc;
        }
        
        // Update app state with latest status
        this.appState.updateState({
          requestStatus: status
        });

        if (this.approved) {
          this.toast.success('Approved! One-time access link sent to your email.');
        } else if (status === 'pending' || status === 'pendingapproval') {
          this.toast.info('Request pending. Waiting for supervisor approval.');
        }
        
        this.submitBusy = false;
        this.fromRequest = false; // Clear flag after first check
      },
      error: (err: any) => {
        console.error(err);
        this.message = err.error?.error || err.message || 'Failed to fetch status.';
        this.toast.error(this.message);
        this.submitBusy = false;
        this.fromRequest = false;
      }
    });
  }

  /**
   * Check for any existing request for the user's email
   * This creates a new request or returns existing one
   */
  checkStatus(): void {
    if (!this.userEmail || this.submitBusy) return;
    this.submitBusy = true;
    this.message = '';
    
    this.tickets.createTicket(this.userEmail, '').subscribe({
      next: (res) => {
        if (res.ok && res.ticketId) {
          this.ticketId = res.ticketId;
          this.approved = !!res.approved;
          this.retrievalExpiresAt = res.passwordRetrievalExpiresAtUtc ?? null;
          
          // Update app state
          this.appState.updateState({
            userEmail: this.userEmail,
            ticketId: res.ticketId,
            requestStatus: res.approved ? 'approved' : 'pending'
          });
          
          if (this.approved) {
            this.toast.success('Approved! One-time access link sent to your email.');
          } else {
            this.toast.info('Request found. Waiting for supervisor approval.');
          }
        } else {
          this.message = res.message ?? 'No request found for this email';
          this.toast.error(this.message);
        }
        this.submitBusy = false;
        this.fromRequest = false; // Clear flag after first check
      },
      error: (err: any) => {
        console.error(err);
        this.message = err.message || 'Server error.';
        this.submitBusy = false;
        this.fromRequest = false;
      }
    });
  }

  /**
   * DEV ONLY: Manually approve the pending request for testing
   */
  bypassApproval(): void {
    if (!this.ticketId || !this.userEmail || this.bypassBusy || !this.isDev) return;
    
    this.bypassBusy = true;
    this.message = '';
    
    this.tickets.devApproveRequest(this.ticketId, this.userEmail).subscribe({
      next: (res) => {
        if (res.ok) {
          this.toast.success('Request approved! Refreshing status...');
          
          // Update state to approved
          this.appState.updateState({ requestStatus: 'approved' });
          
          // Automatically refresh to show updated status
          setTimeout(() => {
            this.fetchStatus();
          }, 1000);
        } else {
          this.message = res.message ?? 'Failed to approve request';
          this.toast.error(this.message);
        }
        this.bypassBusy = false;
      },
      error: (err: any) => {
        console.error('Bypass approval error:', err);
        this.message = err.error?.error || err.error?.message || err.message || 'Server error during approval.';
        this.toast.error(this.message);
        this.bypassBusy = false;
      }
    });
  }
}