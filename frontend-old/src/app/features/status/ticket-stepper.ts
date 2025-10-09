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
  supervisorEmail = '';
  ticketId = '';
  userEmail = '';
  message = '';

  constructor(private router: Router, private tickets: TicketService) {}

  ngOnInit(): void {
    const nav = this.router.getCurrentNavigation();
    this.userEmail = nav?.extras?.state?.['userEmail'] ?? '';
  }

  submit(): void {
    this.tickets.createTicket(this.userEmail, this.supervisorEmail).subscribe({
      next: (res: { ok: boolean; ticketId?: string; message?: string }) => {
        if (res.ok && res.ticketId) {
          this.ticketId = res.ticketId;
          this.message = '';
          (window as any).toast?.('Ticket created. Awaiting approval.');
        } else {
          this.message = res.message ?? 'Failed to create ticket';
          (window as any).toast?.(this.message);
        }
      },
      error: (err: any) => {
        console.error(err);
        this.message = 'Server error.';
        (window as any).toast?.(this.message);
      }
    });
  }
}