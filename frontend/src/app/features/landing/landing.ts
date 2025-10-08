import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PageHeaderComponent } from '../../shared/components/page-header';
@Component({
standalone: true,
imports: [RouterLink, PageHeaderComponent],
template: `
<app-page-header
title="Home"
subtitle="Reset your password with supervisor approval">
<a routerLink="/request" class="btn btn--primary">Start</a>
<a routerLink="/status" class="btn">Get Password</a>
</app-page-header>
<section class="card center" style="min-height:36dvh;">
<div class="stack" style="text-align:center; max-width:680px;">
<h2>Reset your password with supervisor approval</h2>
<p class="help">Use your voice to provide your company email, then we’ll route the request to your supervisor for approval.</p>
<div class="row center mt-4">
<a routerLink="/request" class="btn btn--primary">Start</a>
<a routerLink="/status" class="btn">Get Password</a>
</div>
</div>
</section>
`
})
export class LandingComponent {}