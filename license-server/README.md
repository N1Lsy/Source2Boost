# GhostyVdom License Server

Lightweight .NET 8 + SQLite license service. It stores only HMAC-SHA256 key hashes; plaintext keys are returned only once by the admin generation endpoint.

## Endpoints

- `GET /health` — health check.
- `GET /api/license/public-key` — public ECDSA verification key.
- `POST /api/license/activate` — activates a permanent key and binds it to one device ID. Re-activation from the same device is allowed.
- `POST /admin/licenses/generate` — admin-only batch generation (1–10,000 keys per request).

The private signing key and SQLite database are persisted in `./data`. Back up this directory securely. Never publish `signing-key.pem`, `.env`, or generated key lists.

## Deployment

1. Copy this directory to the VPS.
2. Create `.env` with two independent random secrets. Do not commit the real file.
3. Put the service behind HTTPS using a domain and a reverse proxy (for example Caddy). Do not expose port 8081 publicly.
4. Start it with `docker compose up -d --build`.
5. Check `https://YOUR_DOMAIN/health`.

Example secret generation on the VPS:

```bash
openssl rand -hex 32
```

## Generate keys

Call the admin endpoint over HTTPS. Replace the domain and token:

```bash
curl -sS https://YOUR_DOMAIN/admin/licenses/generate \
  -H "Authorization: Bearer YOUR_LICENSE_ADMIN_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"count":200,"batchName":"STANDARD-2026-01"}' \
  -o keys-batch.json
```

The response contains the plaintext keys once. Store that file privately and delete it from the VPS after securely copying it. The database never stores plaintext keys.

## Security notes

- The server binds to loopback through the supplied Compose file; expose it only through a TLS reverse proxy.
- Activation is atomic: a key can be claimed by one device only; the same device can check in again.
- The ECDSA private signing key is generated on first start and stored in the persistent data directory with owner-only permissions.
- Back up `data/licenses.db` and `data/signing-key.pem` together. Losing the signing key invalidates cached offline licenses.
- A permanent signed token is cached on the PC and verified locally using the public key. Device changes or Windows reinstall may require support/manual reset.
