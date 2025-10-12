import { Routes } from '@angular/router';
import { LandingComponent } from './features/landing/landing';
import { TicketStepperComponent } from './features/status/ticket-stepper';
import { SuccessPanelComponent } from './features/status/success-panel';
import { VoiceCaptureAndConfirm } from './features/voice-capture-and-confrim-email/voice-capture-and-confrim-email';
import { PasswordRetrieveComponent } from './features/retrieve/password-retrieve';
import { hasEmailGuard } from './core/guards/has-email.guard';

export const routes: Routes = [
  { path: '', component: LandingComponent, title: 'Home' },
  { path: 'request', component: VoiceCaptureAndConfirm, title: 'Password Reset' },
  { 
    path: 'status', 
    component: TicketStepperComponent, 
    title: 'Request Status',
    canActivate: [hasEmailGuard]
  },
  { path: 'status/success', component: SuccessPanelComponent, title: 'Success' },
  { path: 'retrieve/:id', component: PasswordRetrieveComponent, title: 'Retrieve Password' },
  { path: '**', redirectTo: '' }
];
