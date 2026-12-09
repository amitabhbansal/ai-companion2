# AI Companion 2 — Frontend

Copied from the original AI Companion React frontend and adapted for this backend.

## Run locally

Start Docker and SQL Server, then Ollama. In the repository root run:

```bash
dotnet run --launch-profile http
```

In a second terminal:

```bash
cd frontend
npm ci
npm run dev
```

Open http://localhost:5174. Vite proxies API and Identity requests to http://localhost:5290.
This separate port and session key keep this app apart from the original frontend.

## Checks

```bash
npm run build
npm run lint
npm test
```

The API adapter maps string message roles to the original UI's numeric convention.
Conversation routes use `/api/chat/conversations`. Companion form limits match API validation.
Leave `VITE_API_URL` blank for the local proxy. Separate-origin deployment needs API CORS configuration.
