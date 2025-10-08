import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { TicketService } from '../../core/services/ticket';
import { PageHeaderComponent } from '../../shared/components/page-header';
import { AlertComponent } from '../../shared/components/alert';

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
  ticketId = '';
  userEmail = '';
  message = '';
  approved = false;
  retrievalExpiresAt: string | null = null;
  submitBusy = false;

  constructor(private router: Router, private tickets: TicketService) {}

  ngOnInit(): void {
    const nav = this.router.getCurrentNavigation();
    const fromNav = nav?.extras?.state?.['userEmail'] ?? '';
    let fromStorage = '';
    try { fromStorage = sessionStorage.getItem('userEmail') || ''; } catch {}
    this.userEmail = fromNav || fromStorage || '';
  }

  submit(): void {
    if (!this.userEmail || this.submitBusy) return;
    this.submitBusy = true;
    this.message = '';
    this.tickets.createTicket(this.userEmail, '').subscribe({
      next: (res: { ok: boolean; ticketId?: string; approved?: boolean; passwordRetrievalExpiresAtUtc?: string; message?: string }) => {
        if (res.ok && res.ticketId) {
          this.ticketId = res.ticketId;
          this.approved = !!res.approved;
          this.retrievalExpiresAt = res.passwordRetrievalExpiresAtUtc ?? null;
          if (this.approved) {
            (window as any).toast?.('Approved. One-time access link sent.');
          } else {
            (window as any).toast?.('Request created. Waiting for supervisor approval.');
          }
        } else {
          this.message = res.message ?? 'Failed to create request';
          (window as any).toast?.(this.message);
        }
        this.submitBusy = false;
      },
      error: (err: any) => {
        console.error(err);
        const apiMsg = err?.error?.error || err?.message || 'Server error.';
        this.message = apiMsg;
        (window as any).toast?.(this.message);
        this.submitBusy = false;
      }
    });
  }
}