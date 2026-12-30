-- ST-120 (design Docs/design/ST-120-work-photo.md; DEC-108, PROV-02.2): someone who has no shop sends a photo of
-- their tools, or of them at work, in place of the shop front. 03 §3.2 names the new kind.
-- The check only gets wider, so every row there is passes it.

ALTER TABLE provider.claim_evidence
  DROP CONSTRAINT claim_evidence_evidence_type_check,
  ADD CONSTRAINT claim_evidence_evidence_type_check CHECK (evidence_type IN
    ('GST_CERTIFICATE','SHOP_ESTABLISHMENT_LICENSE','UTILITY_BILL','TRADE_LICENSE','STOREFRONT_PHOTO',
     'BUSINESS_PHONE_OTP','UDYAM_REGISTRATION','OTHER','WORK_PHOTO'));
