# AetherDispatch Pro 17.2.1

Multi-community host for the Windows tablet. For ER:LC roleplay only.

Run a single instance behind HTTPS. Set DATABASE_URL to the Render internal PostgreSQL connection string and keep AETHER_SETUP_KEY private and stable. The latter protects stored game credentials. Without a database all data is temporary. GET /health reports storage mode. POST /cad accepts the tablet protocol.

Create a CAD account with a Gmail address and a separate password. The address is a login identifier and email ownership is not verified. Create a server, share the invite privately and approve staff under Admin. Configure a server-specific ER:LC Server-Key on the ER:LC panel. The optional original host credential can only be linked with the original owner secret. Never commit credentials, data, logs or recordings.

Back up PostgreSQL and migrate before free database expiry. Monitor storage for body camera files. There is no migration of accounts from the previous single-server test host.
