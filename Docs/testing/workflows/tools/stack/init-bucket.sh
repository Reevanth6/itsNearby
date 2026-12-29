#!/bin/sh
# One-shot local setup (ST-053 A2/Q1): creates the evidence bucket and sets its CORS rule, so the browser's PUT to a
# presigned URL is allowed from the local web only. Runs in compose's object-storage-init; dev-only credentials.
set -eu

endpoint="http://object-storage:8333"
bucket="itsnearby-evidence"
signature="aws:amz:us-east-1:s3"
credentials="itsnearby:itsnearby-dev-secret"
attempts=15

# Storage reports healthy a moment before it takes buckets, so a refused create is tried again.
attempt=1
while :; do
  status="$(curl -s -o /dev/null -w '%{http_code}' --aws-sigv4 "$signature" --user "$credentials" \
    -X PUT "$endpoint/$bucket" || true)"
  # 200: created; 409: it exists already, which is what was wanted.
  if [ "$status" = 200 ] || [ "$status" = 409 ]; then break; fi
  if [ "$attempt" -ge "$attempts" ]; then echo "bucket create answered $status"; exit 1; fi
  attempt=$((attempt + 1))
  sleep 2
done

status="$(curl -s -o /dev/null -w '%{http_code}' --aws-sigv4 "$signature" --user "$credentials" -X PUT \
  -H 'Content-Type: application/xml' --data-binary @/etc/seaweedfs/cors.xml "$endpoint/$bucket?cors" || true)"
if [ "$status" != 200 ]; then echo "bucket CORS answered $status"; exit 1; fi
echo "bucket $bucket is ready, CORS set"
