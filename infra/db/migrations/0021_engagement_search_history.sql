-- ST-033 (DEC-020): a signed-in user's search history (ENG-02, API-30.7). engagement.search_history is the 03 §3.7
-- DDL. Additions, listed for the 03 §3.7 update in ST-086:
--   ux_search_hist_user_query    one entry per query and user (case ignored): a repeated search moves to the top,
--                                and two replicas recording it at once can't keep it twice (ENG-02, CS-46).
--   ix_search_hist_searched_at   the worker's 90-day purge (03 §3.7 retention, OD-11) reads by age across users.
--   search_history_settings      ENG-02 "disable history recording": a row only once the user changes the setting.

CREATE TABLE engagement.search_history (           -- user-visible recent searches; privacy minimised
  id uuid PRIMARY KEY, user_id uuid NOT NULL, query_text text NOT NULL CHECK (char_length(query_text) <= 200),
  locale text, locality_id uuid,                   -- no raw coordinates stored
  filters jsonb, searched_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX ix_search_hist_user ON engagement.search_history(user_id, searched_at DESC);
CREATE UNIQUE INDEX ux_search_hist_user_query ON engagement.search_history(user_id, lower(query_text));
CREATE INDEX ix_search_hist_searched_at ON engagement.search_history(searched_at);
-- retention: keep last 50 per user, purge > 90 days (Build default (provisional), OD-11)

CREATE TABLE engagement.search_history_settings (
  user_id uuid PRIMARY KEY,
  is_recording_enabled boolean NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  version    integer     NOT NULL DEFAULT 1);
CREATE TRIGGER trg_search_history_settings_touch BEFORE UPDATE ON engagement.search_history_settings
  FOR EACH ROW EXECUTE FUNCTION platform.touch_row();
