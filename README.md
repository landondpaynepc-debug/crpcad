# Carolina Roleplay CAD host

Single-community backend for the AetherDispatch Pro Windows tablet. For ER:LC roleplay only.

The server handles registration, supervisor approval, automatic unit assignment, radio and the private ER:LC feed. Never commit credentials, recordings or database files.

Run a single instance behind HTTPS. The host exposes GET /health for readiness and POST /cad for the member application. Configure secrets in the hosting environment. Free hosting is for testing. Local recordings can disappear on restart. Use fictional information only.
