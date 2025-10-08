import { environment } from 'environments/environment';

/**
 * Resolve the API base URL at runtime.
 * Priority:
 * 1) window.__API_BASE__ (if set via script)
 * 2) <meta name="api-base" content="..."> (if present)
 * 3) environment.apiBase (build-time default)
 */
export function getApiBase(): string {
  try {
    const win = window as any;
    if (typeof win.__API_BASE__ === 'string' && win.__API_BASE__) {
      return win.__API_BASE__ as string;
    }
    const meta = document.querySelector('meta[name="api-base"]') as HTMLMetaElement | null;
    if (meta && meta.content) {
      return meta.content;
    }
  } catch {
    // ignore (e.g., during server-side rendering)
  }
  return environment.apiBase;
}


