-- ST-119 s2 (DEC-104 item 2): every search asks which listings several people say may be a fraud, so it reads the open
-- frauds alone, and no other report slows it. The index holds all it asks for. Additive.
CREATE INDEX ix_report_case_serious ON trust.report_cases (staff_due_at) INCLUDE (people, subject_id)
  WHERE status = 'OPEN' AND reason = 'SUSPICIOUS_BEHAVIOR';
