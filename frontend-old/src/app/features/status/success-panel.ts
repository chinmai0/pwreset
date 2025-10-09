import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PageHeaderComponent } from '../../shared/components/page-header';
@Component({
standalone: true,
imports: [RouterLink, PageHeaderComponent],
template: `
<app-page-header title="Status" subtitle="Request complete"></app-page-header>
<section class="card center" style="min-height:40dvh; text-align:center;">
<div>
<h2>Success n</h2>
<p class="help mt-2">Your supervisor approved the request. A new password was sent to your secondary <div class="row mt-4 center">
<a routerLink="/" class="btn btn--primary">Back to Home</a>
<a routerLink="/status" class="btn">View Status</a>
</div>
</div>
</section>
`
})
export class SuccessPanelComponent {}