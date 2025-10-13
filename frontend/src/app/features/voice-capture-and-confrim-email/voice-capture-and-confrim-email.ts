import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { MaskEmailPipe } from '../../shared/pipes/mask-email.pipe';
import { AutoFocusDirective } from '../../shared/directives/auto-focus';
import { UserService } from '../../core/services/user';
import { PageHeaderComponent } from '../../shared/components/page-header';
import { AlertComponent } from '../../shared/components/alert';
import { SpeechService } from '../../core/services/speech';
import { TicketService } from '../../core/services/ticket';
import { AppStateService } from '../../core/services/app-state.service';
import { ToastService } from '../../core/services/toast.service';
import { environment } from 'environments/environment';

@Component({
  standalone: true,
  selector: 'app-voice-capture-and-confirm',
  imports: [
    CommonModule,
    FormsModule,
    RouterLink,
    MaskEmailPipe,
    AutoFocusDirective,
    PageHeaderComponent,
    AlertComponent
  ],
  templateUrl: 'voice-capture-and-confrim-email.html',
  styleUrls: ['voice-capture-and-confrim-email.css']
})
export class VoiceCaptureAndConfirm implements OnInit {
  private tickets = inject(TicketService);
  private appState = inject(AppStateService);
  private toast = inject(ToastService);

  email = '';
  message = '';
  isListening = false;
  step: 'capture' | 'confirm' = 'capture';
  assistantResponse = 'Welcome! Press the button and say your email address.';
  isDev = !environment.production;
  showChoices = false;
  requestBusy = false;
  devEmailInput = '';

  constructor(
    private router: Router,
    private users: UserService,
    private speech: SpeechService
  ) {}

  ngOnInit(): void {
    // Check if there's already a user email in state
    const existingEmail = this.appState.userEmail();
    if (existingEmail) {
      // Pre-populate with existing email and go to confirm/choices
      this.email = existingEmail;
      this.devEmailInput = existingEmail;
      this.step = 'confirm';
      this.showChoices = true; // Skip re-validation, user already validated
      this.assistantResponse = `Welcome back! You're logged in as ${existingEmail}. Choose to request a new password reset or check status.`;
    }
    
    // Speak the initial welcome message when the component loads.
    if (!this.isDev && !existingEmail) {
      this.speech.speakText(this.assistantResponse);
    }
  }

  useDevEmail(): void {
    if (!this.devEmailInput) return;
    this.email = this.devEmailInput.toLowerCase().trim();
    this.step = 'confirm';
    this.assistantResponse = `Email entered: ${this.email}. Click "Yes, Looks Good" to confirm.`;
  }

  async handleVoiceCommand() {
    this.isListening = true;
    this.message = ''; // Clear previous messages

    try {
      let transcript = '';
      if (this.step === 'capture') {
        // First, tell the user you're listening.
        await this.speakAndSetResponse("I'm listening for the email address.");
        // Then, start capturing their speech.
        transcript = await this.speech.startListening();
        this.handleEmailCapture(transcript);
      } else if (this.step === 'confirm') {
        // First, tell the user you're listening for their confirmation.
        await this.speakAndSetResponse("Listening for your confirmation...");
        // Then, start capturing their speech.
        transcript = await this.speech.startListening();
        this.handleConfirmation(transcript);
      }
    } catch (err) {
      console.error(err);
      this.speakAndSetResponse('I had trouble understanding. Please try again.');
    } finally {
      this.isListening = false;
    }
  }

  private handleEmailCapture(transcript: string) {
    // Regex to find an email address within a larger string of text.
    const emailRegex = /\b[a-zA-Z0-9_.+-]+@[a-zA-Z0-9-]+\.[a-zA-Z0-9-.]+\b/;
    const match = transcript.match(emailRegex);

    if (match) {
      // If a match is found, extract the first result.
      this.email = match[0].toLowerCase();
      this.step = 'confirm'; // Move to the confirmation step

      // Ask the user to confirm the extracted email.
      const speakableEmail = this.email.replace(/@/g, ' at ').replace(/\./g, ' dot ');
      const question = `I have your email as ${speakableEmail}. Is that correct?`;
      this.speakAndSetResponse(question);
    } else {
      // If no email pattern was found in the speech.
      this.speakAndSetResponse("I'm sorry, I didn't catch an email address. Please try again.");
    }
  }

  // FIX: Removed 'private' to make it accessible from the template
  async handleConfirmation(confirmation: string) {
    if (confirmation.toLowerCase().includes('yes')) {
      await this.speakAndSetResponse('Thank you. Validating now.');
      this.confirmEmail(); // Proceed with validation
    } else {
      // If not "yes", reset to capture the email again.
      this.email = '';
      this.step = 'capture';
      this.devEmailInput = '';
      await this.speakAndSetResponse('My apologies. Please press the button and say your email address again.');
    }
  }

  confirmEmail(): void {
    if (!this.email) return;
    this.message = '';
    
    this.users.validateUser(this.email).subscribe({
      next: (res: { ok: boolean; user?: any; message?: string }) => {
        if (res.ok) {
          // Save the confirmed email to app state
          this.appState.setUserEmail(this.email);
          this.showChoices = true;
          
          if (!this.isDev) {
            this.speakAndSetResponse('Email confirmed. Choose to request a password reset or check an existing request status.');
          } else {
            this.toast.success('Email validated successfully.');
          }
        } else {
          this.message = res.message ?? 'User not found.';
          this.toast.error(this.message);
          this.email = '';
          this.step = 'capture';
          this.devEmailInput = '';
        }
      },
      error: (err: any) => {
        console.error('User validation error:', err);
        
        // Provide specific error messages based on status
        if (err.status === 404) {
          this.message = 'User not found. Please check the email address.';
        } else if (err.status === 400) {
          this.message = 'Invalid email format.';
        } else {
          this.message = err.error?.error || err.error?.message || err.message || 'Server error validating user.';
        }
        
        this.toast.error(this.message);
        this.email = '';
        this.step = 'capture';
        this.devEmailInput = '';
      }
    });
  }

  requestReset(): void {
    if (!this.email || this.requestBusy) return;
    this.requestBusy = true;
    this.message = '';

    this.tickets.createTicket(this.email, '').subscribe({
      next: (res) => {
        if (res.ok && res.ticketId) {
          // Update app state with ticket information
          this.appState.updateState({
            userEmail: this.email,
            ticketId: res.ticketId,
            requestStatus: res.approved ? 'approved' : 'pending'
          });

          const statusMsg = res.approved 
            ? 'Request already approved! Check your email for the access link.' 
            : 'Password reset request created successfully.';
          
          this.toast.success(statusMsg);
          
          // Navigate to status page with state
          this.router.navigate(['/status'], { 
            state: { 
              userEmail: this.email,
              ticketId: res.ticketId,
              fromRequest: true
            } 
          });
        } else {
          this.message = res.message ?? 'Failed to create request';
          this.toast.error(this.message);
          this.requestBusy = false;
        }
      },
      error: (err: any) => {
        console.error('Request reset error:', err);
        
        // Handle specific error scenarios
        if (err.status === 409) {
          this.message = 'You already have an active request. Please check its status instead.';
          this.toast.warn(this.message);
        } else if (err.status === 404) {
          this.message = 'User not found or invalid email.';
          this.toast.error(this.message);
        } else {
          this.message = err.error?.error || err.error?.message || err.message || 'Server error while creating request.';
          this.toast.error(this.message);
        }
        
        this.requestBusy = false;
      }
    });
  }

  resetFlow(): void {
    this.email = '';
    this.devEmailInput = '';
    this.message = '';
    this.step = 'capture';
    this.showChoices = false;
    this.requestBusy = false;
    this.assistantResponse = 'Welcome! Press the button and say your email address.';
    
    // Clear the app state when starting over
    this.appState.clear();
    
    // Optionally speak the reset message
    if (!this.isDev) {
      this.speech.speakText(this.assistantResponse);
    }
  }

  private async speakAndSetResponse(text: string) {
    this.assistantResponse = text;
    await this.speech.speakText(text);
  }

}