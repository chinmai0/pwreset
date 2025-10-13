// Node.js polyfills for browser compatibility
// This file provides browser-compatible implementations or stubs for Node.js modules

// Global polyfills
(globalThis as any).global = globalThis;
(globalThis as any).process = {
  env: {},
  nextTick: (fn: () => void) => Promise.resolve().then(() => fn()),
  platform: 'browser',
  version: 'v16.0.0',
  versions: { node: '16.0.0' },
};

// Buffer polyfill (minimal implementation)
if (!(globalThis as any).Buffer) {
  (globalThis as any).Buffer = {
    from: (data: any) => new Uint8Array(data),
    isBuffer: () => false,
    alloc: (size: number) => new Uint8Array(size),
    allocUnsafe: (size: number) => new Uint8Array(size),
  };
}

// URL polyfill
(globalThis as any).URL =
  (globalThis as any).URL ||
  class URL {
    constructor(
      public href: string,
      base?: string,
    ) {
      if (base) {
        // Simple base URL resolution
        this.href = new window.URL(href, base).href;
      }
    }

    get protocol() {
      return this.href.split(':')[0] + ':';
    }
    get hostname() {
      const match = this.href.match(/\/\/([^\/]+)/);
      return match ? match[1].split(':')[0] : '';
    }
    get port() {
      const match = this.href.match(/:(\d+)/);
      return match ? match[1] : '';
    }
    get pathname() {
      const match = this.href.match(/\/\/[^\/]+(\/.*)$/);
      return match ? match[1].split('?')[0] : '/';
    }
  };

// Minimal util polyfill
(globalThis as any).util = {
  inherits: (constructor: any, superConstructor: any) => {
    constructor.super_ = superConstructor;
    constructor.prototype = Object.create(superConstructor.prototype, {
      constructor: {
        value: constructor,
        enumerable: false,
        writable: true,
        configurable: true,
      },
    });
  },
  format: (f: string, ...args: any[]) => {
    let i = 0;
    return f.replace(/%[sdj%]/g, (x: string): string => {
      if (x === '%%') return '%';
      if (i >= args.length) return x;
      switch (x) {
        case '%s':
          return String(args[i++]);
        case '%d':
          return String(Number(args[i++]));
        case '%j':
          try {
            return JSON.stringify(args[i++]);
          } catch (_) {
            return '[Circular]';
          }
        default:
          return x;
      }
    });
  },
};

// Minimal assert polyfill
(globalThis as any).assert = (condition: any, message?: string) => {
  if (!condition) {
    throw new Error(message || 'Assertion failed');
  }
};
(globalThis as any).assert.ok = (globalThis as any).assert;
(globalThis as any).assert.equal = (actual: any, expected: any, message?: string) => {
  if (actual !== expected) {
    throw new Error(message || `${actual} !== ${expected}`);
  }
};

// Stub for https-proxy-agent and other Node.js networking modules
(globalThis as any).require = (id: string) => {
  switch (id) {
    case 'url':
      return {
        parse: (urlStr: string) => {
          const url = new window.URL(urlStr);
          return {
            protocol: url.protocol,
            hostname: url.hostname,
            port: url.port,
            pathname: url.pathname,
            search: url.search,
            hash: url.hash,
            href: url.href,
          };
        },
        format: (urlObj: any) => {
          return `${urlObj.protocol}//${urlObj.hostname}${urlObj.port ? ':' + urlObj.port : ''}${urlObj.pathname || ''}${urlObj.search || ''}${urlObj.hash || ''}`;
        },
      };
    case 'util':
      return (globalThis as any).util;
    case 'assert':
      return (globalThis as any).assert;
    case 'https-proxy-agent':
      return class HttpsProxyAgent {
        constructor() {}
      };
    case 'fs':
    case 'net':
    case 'tls':
    case 'ws':
      return {};
    default:
      throw new Error(`Module '${id}' not found`);
  }
};

// WebSocket polyfill for 'ws' module compatibility
if (!(globalThis as any).WebSocket && typeof window !== 'undefined') {
  (globalThis as any).WebSocket = window.WebSocket;
}

export {};
