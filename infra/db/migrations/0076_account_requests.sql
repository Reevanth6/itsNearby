-- ST-115 (design Docs/design/ST-115-account-and-data.md §3.3, security review S-7): a STEP_UP code is sent for one
-- action and unlocks no other, so nobody can ask for "the code for your file" and delete the account with it. The
-- values are StepUpPurposes.All (Identity.Contracts), checked in code. Codes live 5 minutes, so none waits for a
-- backfill: a STEP_UP code sent before this has no action and unlocks nothing; the person asks for another. Listed
-- for the 03 §3.1 update in ST-086.
ALTER TABLE identity.otp_challenges ADD COLUMN step_up_purpose text;
ALTER TABLE identity.otp_challenges ADD CONSTRAINT ck_otp_step_up_purpose
  CHECK (step_up_purpose IS NULL OR purpose = 'STEP_UP');

-- §3.1, S-2: the session family that last confirmed a request with a code, and when. For a short while after that, the
-- same browser downloads the file without another code; any other session, or a later one, needs its own.
ALTER TABLE identity.deletion_requests
  ADD COLUMN confirmed_family_id uuid,
  ADD COLUMN confirmed_at timestamptz;
