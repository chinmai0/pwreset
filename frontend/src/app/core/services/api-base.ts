import { environment } from 'environments/environment';

// Allows overriding via a global set at runtime (e.g., in index.html):
// <meta name="api-base" content="https://your-func.azurewebsites.net/api" />
// <script>window.__API_BASE__ = document.querySelector('meta[name="api-base"]')?.getAttribute('content') || undefined;</script>
export const API_BASE: string = (window as any).__API_BASE__ ?? environment.apiBase;


