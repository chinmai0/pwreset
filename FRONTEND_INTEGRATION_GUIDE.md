# Frontend ↔ Backend Integration & Setup Guide

This guide explains what changed to integrate the Angular frontend with the Azure Functions backend, and how to run it locally or point it to a different Function App host at deploy-time.

## What Changed (Integration Summary)

- Backend
  - Added `SpeechTokenGet` function: `GET /api/speech-token` issues Azure Speech Service tokens.
  - Set `UsersGet` and `ResetStatus` to `AuthorizationLevel.Anonymous` for local development ease.
- Frontend
  - Runtime API base override:
    - New helper `src/app/core/services/api-base.ts` reads `window.__API_BASE__` or falls back to environment.
    - `index.html` can set `window.__API_BASE__` via a `<meta name="api-base" ...>` or a small script, letting you target any Function App without rebuilding.
  - Service integrations:
    - `speech.ts` → `GET {API_BASE}/speech-token` for tokens.
    - `user.ts` → `GET {API_BASE}/users/{email}` (maps to `{ ok: true, user }`).
    - `ticket.ts` →
      - `POST {API_BASE}/reset/request` to create/prompt approval/issue link.
      - `GET {API_BASE}/reset/{id}/status` to poll status.
  - Dev environment base:
    - `src/environments/environment.ts` uses `apiBase: '/api'` to work with the Angular proxy in dev.

## Local Development

Prereqs: Node 18+, Angular CLI v20+, Azure Functions backend running locally (.NET 8 + Azure Functions Core Tools).

1) Start the backend

- Ensure `local.settings.json` is configured (Cosmos, encryption key, etc.).
- Add Speech settings: `SPEECH_KEY` and `SPEECH_REGION`.
- Run:
```powershell
func start
```

2) Start the frontend

- From `frontend/`:
```powershell
npm install
npm start
```
- Dev server: `http://localhost:4200`
- Proxy: `frontend/proxy.conf.json` forwards `/api` → `http://localhost:7071` (no rebuild needed).

## Deploying Frontend Against Any Function App (Cross-Account)

Set the API base at runtime in the deployed `index.html` so the same build works for any Function App.

Option A: Meta tag (recommended)
```html
<meta name="api-base" content="https://<your-func>.azurewebsites.net/api" />
```

Option B: Script assignment (equivalent)
```html
<script>window.__API_BASE__ = 'https://<your-func>.azurewebsites.net/api';</script>
```

Notes:
- The app reads `window.__API_BASE__` at runtime in `api-base.ts`.
- If not provided, it falls back to the environment default (`/api` in dev).

## Backend Endpoints Used by Frontend

- `GET /api/users/{email}` → checks if user exists. Returns basic profile.
- `POST /api/reset/request` →
  - First call: creates `PendingApproval` request and notifies supervisor (no link).
  - Second call (after approval or bypass): issues password and 10‑minute retrieval link.
- `GET /api/reset/{id}/status` → request status.
- `GET /api/reset/{id}/password` → returns password once (consumes it).
- `GET /api/speech-token` → Azure Speech token for microphone transcription.

## Configuration Matrix

- Local dev (default)
  - Frontend: `environment.ts` → `apiBase: '/api'`.
  - Proxy: `frontend/proxy.conf.json` forwards `/api` → `http://localhost:7071`.
  - Backend: Functions on port `7071`.
- Deployed frontend (cross-account)
  - Inject meta/script into `index.html` with full API base: `https://<func>.azurewebsites.net/api`.
  - No rebuild required.

## Troubleshooting

- 404/401/403 from API
  - Confirm API base is correct (meta/script in `index.html`).
  - In production, some endpoints may require function keys/auth; adjust `AuthorizationLevel` and client headers accordingly.
- Speech errors
  - Ensure `SPEECH_KEY` and `SPEECH_REGION` are present in backend settings.
- CORS
  - If hosting the frontend separately, configure CORS on the Function App to allow the frontend origin.

## Files Touched

- Backend
  - `Functions/SpeechTokenGet.cs` (added)
  - `Functions/UsersGet.cs` (auth → Anonymous)
  - `Functions/ResetStatus.cs` (auth → Anonymous)
- Frontend
  - `src/app/core/services/api-base.ts` (added)
  - `src/app/core/services/speech.ts`
  - `src/app/core/services/user.ts`
  - `src/app/core/services/ticket.ts`
  - `src/environments/environment.ts` (dev base `/api`)
  - `src/index.html` (runtime API base hook)
