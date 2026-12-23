-- ST-094 (ADR-07; design Docs/design/ST-094-sign-in-codes.md §4): how many sign-in codes went out each day on each
-- channel, all phones together, against the cap they were counted under. Additive; the previous release doesn't count.
-- One row a day and channel, with no personal data, so nothing purges it. day is the date in Asia/Kolkata.
CREATE TABLE identity.otp_daily_sends (
  day       date    NOT NULL,
  channel   text    NOT NULL CHECK (channel IN ('SMS','WHATSAPP')),
  sends     integer NOT NULL CHECK (sends >= 0),
  daily_cap integer NOT NULL CHECK (daily_cap > 0),
  PRIMARY KEY (day, channel)
);
