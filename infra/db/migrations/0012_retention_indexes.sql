-- ST-017: indexes for the hourly retention purges (ARC-04.8, 05 §4) and the recurring-job scheduler. Each purge
-- deletes by a time column, and the scheduler checks a dedup key in every job status. Listed for ST-086.

CREATE INDEX ix_otp_created ON identity.otp_challenges(created_at);
CREATE INDEX ix_step_up_grants_expiry ON identity.step_up_grants(expires_at);
CREATE INDEX ix_sessions_refresh_expiry ON identity.sessions(refresh_expires_at);
CREATE INDEX ix_data_exports_expiry ON identity.data_exports(expires_at);

CREATE INDEX ix_idempotency_expires ON platform.idempotency_keys(expires_at);
CREATE INDEX ix_jobs_finished ON platform.jobs(updated_at) WHERE status IN ('SUCCEEDED','CANCELLED','DEAD');
CREATE INDEX ix_jobs_dedup_key ON platform.jobs(dedup_key) WHERE dedup_key IS NOT NULL;
-- Deleting a job checks job_attempts' foreign key; without this every delete scans the attempts.
CREATE INDEX ix_job_attempts_job ON platform.job_attempts(job_id);
