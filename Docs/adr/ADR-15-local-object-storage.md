# ADR-15 Local object storage: SeaweedFS replaces MinIO

Status: **APPROVED** (2026-11-29, product owner)
Scope: **local development and CI only.** Staging and production keep DigitalOcean Spaces (ADR-04).

## Context

- `infra/docker-compose.yml` ran MinIO as the local S3-compatible store behind `IObjectStorage` (ReqSec/03 §1.8, ARC-08.1).
- **MinIO no longer publishes container images.** `docker compose up` failed: `pull access denied for minio/minio`.
  - Evidence, 2026-11-29: `docker manifest inspect minio/minio:RELEASE.2025-04-22T22-12-26Z` returned "denied: requested access to the resource is denied".
  - The `quay.io/minio/minio` copy of the same tag returned 401.
- ST-002 made MinIO opt-in as a temporary measure. Object storage becomes necessary at ST-050 (claim evidence uploads, behind the malware-scan adapter).
- **Constraints:**
  - ADR-04 portability: only S3-compatible APIs, so the app code is the same against the local store and Spaces.
  - A single container that starts in seconds, without manual cluster setup.
  - A permissive licence, an actively maintained project, and pinned image tags.

## Options

| | A. SeaweedFS (`chrislusf/seaweedfs`) | B. Garage | C. RustFS | D. Build MinIO from source ourselves |
|---|---|---|---|---|
| S3 API fit for our use (signed PUT/GET, presigned URLs, HEAD, copy, delete) | Yes | Yes | Yes | Yes (reference implementation) |
| Single-container start | `weed server -s3`, one command | Needs a layout/assign step after the first start | Yes | Yes |
| Licence | Apache-2.0 | AGPL-3.0 | Apache-2.0 | AGPL-3.0 |
| Maturity / maintenance | Mature (since 2015), frequent releases (4.50–4.55 in Oct–Nov 2026) | Mature, smaller team | Younger project | We maintain the image and patches |
| Ongoing cost to us | Bump the pinned tag | Bump the tag, plus the init script | Bump the tag | A build pipeline and CVE tracking |
| Startup locally | ≈ 6 s to healthy | Similar, after init | Similar | Similar |

## Decision

**A. SeaweedFS**, image pinned to `chrislusf/seaweedfs:4.53` (released 2026-11-08). The compose service is named `object-storage`, so the vendor is not part of the service name.
- **Ports:** S3 on container port 8333, mapped to host port 9000, so `Storage__S3Endpoint=http://localhost:9000` in `.env.example` is unchanged.
- **Credentials:** dev-only values in `infra/seaweedfs/s3.json`, matching `.env.example`. The image runs with S3 authentication on: unsigned requests get 403.
- **Healthcheck:** `GET /healthz`.
- **Verification:** the `local-stack` CI smoke test (`infra/scripts/local-stack-smoke.sh`) checks the healthcheck, a signed put/get round trip, and that unsigned requests are rejected.

## Consequences

- **Positive:** `docker compose up` works again with all ARC-08.1 dependencies. The licence is permissive. The service name and endpoint don't depend on the vendor.
- **Negative:** local behaviour can differ from DigitalOcean Spaces at the edges, such as error XML details, CORS defaults and presigned URL expiry limits. Before ST-050 merges, its upload integration tests must also run once against a Spaces staging bucket (ST-084).
- **Migration / rollback:** no data migration is needed, because local data is disposable. To switch vendor, change the `object-storage` image and its command. App code and `.env` don't change.

## Revisit when

- SeaweedFS stops publishing images or has an unpatched critical CVE; or
- ST-050 finds an S3 behaviour gap against Spaces that the adapter cannot absorb.
