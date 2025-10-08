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
import { AppStateService } from '../../core/services/app-state.service';
import { ToastService } from '../../core/services/toast.service';
import { environment } from '../../../environments/environment';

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
export class EmailConfirmComponent implements OnInit {
  private router = inject(Router);
  private users = inject(UserService);
  private speech = inject(SpeechService);
  private appState = inject(AppStateService);
  private toast = inject(ToastService);

  email = '';
  message = '';

  constructor() {
    // Retrieve email from navigation state or app state
    const navEmail = this.router.getCurrentNavigation()?.extras?.state?.['email'] ?? '';
    this.email = navEmail || this.appState.userEmail() || '';
  }

  ngOnInit(): void {
    // If an email exists when the component loads, ask for voice confirmation.
    if (this.email && environment.enableVoiceConfirmation) {
      this.askForConfirmationByVoice();
    }
  }

  /**
   * Asks the user to confirm the captured email address using text-to-speech
   * and listens for a "yes" or "no" response.
   */
  private async askForConfirmationByVoice() {
    // Format the email to be spoken clearly (e.g., "at" instead of "@")
    const speakableEmail = this.email.replace(/@/g, ' at ').replace(/\./g, ' dot ');
    const question = `I have your email as ${speakableEmail}. Is that correct? Please say yes or no.`;

    try {
      // 1. Ask the question out loud
      await this.speech.speakText(question);

      // 2. Listen for the user's response
      const response = await this.speech.startListening();

      // 3. Process the response
      if (response && response.toLowerCase().includes('yes')) {
        await this.speech.speakText('Thank you. Validating now.');
        this.validate(); // If "yes", proceed with validation
      } else {
        await this.speech.speakText('My apologies. Please use the "Re-record" button to try again.');
      }
    } catch (error) {
      console.error('Voice confirmation failed:', error);
      // Fallback message if speech recognition fails
      await this.speech.speakText('I had trouble understanding. Please use the buttons on the screen to continue.');
    }
  }

  /**
   * Validates the user's email against the backend service.
   * This method can be triggered by voice or by clicking the "Looks good" button.
   */
  validate() {
    this.users.validateUser(this.email).subscribe({
      next: (res) => {
        if (res.ok) {
          this.toast.success('User found');
          this.appState.setUserEmail(this.email);
          this.router.navigate(['/status'], { state: { userEmail: this.email } });
        } else {
          this.message = res.message ?? 'User not found.';
        }
      },
      error: (err: any) => {
        console.error(err);
        this.message = err.message || 'Server error';
      }
    });
  }
}