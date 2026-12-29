-- ST-120 (design Docs/design/ST-120-work-photo.md; DEC-106 item 2, PROV-02.2): someone who works from home sends a
-- photo of their tools, or of them at work, in place of the shop front. Listed for the 03 §3.2 update in ST-086:
--   claim_evidence.evidence_type   WORK_PHOTO.
-- The check only gets wider, so every row there is passes it.

ALTER TABLE provider.claim_evidence
  DROP CONSTRAINT claim_evidence_evidence_type_check,
  ADD CONSTRAINT claim_evidence_evidence_type_check CHECK (evidence_type IN
    ('GST_CERTIFICATE','SHOP_ESTABLISHMENT_LICENSE','UTILITY_BILL','TRADE_LICENSE','STOREFRONT_PHOTO',
     'BUSINESS_PHONE_OTP','UDYAM_REGISTRATION','OTHER','WORK_PHOTO'));
