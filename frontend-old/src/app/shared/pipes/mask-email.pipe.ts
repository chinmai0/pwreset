import { Pipe, PipeTransform } from '@angular/core';

@Pipe({ name: 'maskEmail', standalone: true })
export class MaskEmailPipe implements PipeTransform {
  transform(email: string | null | undefined): string {
    if (!email) return '';
    const [u, d] = email.split('@');
    if (!u || !d) return email;
    return `${u[0]}***@${d}`;
  }
}
