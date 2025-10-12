import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PageHeaderComponent } from '../../shared/components/page-header';
@Component({
standalone: true,
imports: [RouterLink, PageHeaderComponent],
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
<p class="help" style="font-size: 15px; line-height: 1.6;">
  <strong>How it works:</strong><br>
  1. Provide your work email (voice or text)<br>
  2. Choose to request a new password reset or check an existing request<br>
  3. For new requests: Your supervisor will be notified for approval<br>
  4. Once approved: You'll receive a secure one-time link via email
</p>
<a routerLink="/request" class="btn btn--primary mt-4">Get Started</a>
</div>
</section>
`
})
export class LandingComponent {}