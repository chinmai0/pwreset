import { Routes } from '@angular/router';
import { LandingComponent } from './features/landing/landing';
import { VoiceCaptureComponent } from './features/request/voice-capture';
import { EmailConfirmComponent } from './features/request/email-confirm';
import { TicketStepperComponent } from './features/status/ticket-stepper';
import { SuccessPanelComponent } from './features/status/success-panel';
import { VoiceCaptureAndConfirm } from './features/voice-capture-and-confrim-email/voice-capture-and-confrim-email';

export const routes: Routes = [
  { path: '', component: LandingComponent, title: 'Home' },
  { path: 'request', component: VoiceCaptureAndConfirm, title: 'Voice Capture' },
  { path: 'request/confirm', component: EmailConfirmComponent, title: 'Confirm Email' },
  { path: 'status', component: TicketStepperComponent, title: 'Ticket Status' },
  { path: 'status/success', component: SuccessPanelComponent, title: 'Success' },
  { path: '**', redirectTo: '' }
];
