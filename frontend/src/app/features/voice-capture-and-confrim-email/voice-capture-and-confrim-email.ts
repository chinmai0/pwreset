import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { MaskEmailPipe } from '../../shared/pipes/mask-email.pipe';
import { AutoFocusDirective } from '../../shared/directives/auto-focus';
import { UserService } from '../../core/services/user';
import { PageHeaderComponent } from '../../shared/components/page-header';
import { AlertComponent } from '../../shared/components/alert';
import { SpeechService } from '../../core/services/speech';
import { environment } from 'environments/environment';

@Component({
  standalone: true,
  selector: 'app-voice-capture-and-confirm',
  imports: [
    CommonModule,
    FormsModule,
    MaskEmailPipe,
    AutoFocusDirective,
    PageHeaderComponent,
    AlertComponent
  ],
  templateUrl: 'voice-capture-and-confrim-email.html',
  styleUrls: ['voice-capture-and-confrim-email.css']
})
export class VoiceCaptureAndConfirm implements OnInit {
  email = '';
  message = '';
  isListening = false;
  step: 'capture' | 'confirm' = 'capture';
  assistantResponse = 'Welcome! Press the button and say your email address.';
  isDev = !environment.production;
  // Enable STT/TTS by default. Set to true only if you want text-only dev mode.
  devTextOnly = false;

  constructor(
    private router: Router,
    private users: UserService,
    private speech: SpeechService
  ) {}

  ngOnInit(): void {
    // In development text-only mode, avoid using TTS
    if (this.isDev && this.devTextOnly) {
      this.assistantResponse = 'Enter your work email below and click "Looks good".';
      return;
    }
    // Speak the initial welcome message when the component loads.
    this.speech.speakText(this.assistantResponse);
  }

  async handleVoiceCommand() {
    // Dev text-only mode: skip STT path
    if (this.isDev && this.devTextOnly) {
      this.assistantResponse = 'Text-only mode: type your email and click "Looks good".';
      this.isListening = false;
      return;
    }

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
        // No longer handling confirm here; confirm is a separate route/page.
        this.isListening = false;
      }
    } catch (err) {
      console.error(err);
      this.speakAndSetResponse('I had trouble understanding. Please try again.');
    } finally {
      this.isListening = false;
    }
  }

  // Toggle mic: start if idle, stop if currently listening
  toggleMic() {
    if (this.isListening) {
      this.speech.cancelListening();
      this.isListening = false;
      this.assistantResponse = 'Stopped listening. Press the button to try again.';
      return;
    }
    this.handleVoiceCommand();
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
      const question = `I have your email as ${speakableEmail}.`;
      this.speakAndSetResponse(question);
      // Navigate to confirm step
      this.router.navigate(['/request/confirm'], { state: { email: this.email } });
    } else {
      // If no email pattern was found in the speech.
      this.speakAndSetResponse("I'm sorry, I didn't catch an email address. Please try again.");
    }
  }

  // Dev-only button path → navigate to confirm page
  goToConfirm() {
    if (!this.email) return;
    this.router.navigate(['/request/confirm'], { state: { email: this.email } });
  }

  private async speakAndSetResponse(text: string) {
    this.assistantResponse = text;
    await this.speech.speakText(text);
  }

  validate() {
    if (!this.email) return;
    this.users.validateUser(this.email).subscribe({
      next: (res: { ok: boolean; user?: any; message?: string }) => {
        if (res.ok) {
          (window as any).toast?.('User confirmed. Proceeding to supervisor step.');
          this.router.navigate(['/status'], { state: { userEmail: this.email } });
        } else {
          this.message = res.message ?? 'User not found.';
        }
      },
      error: (err: any) => {
        console.error(err);
        this.message = 'Server error.';
      }
    });
  }
}